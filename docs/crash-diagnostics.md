# Crash diagnostics

TMLPocket 0.1.27/build 48 connects game failures and interrupted runs to Settings → About → Diagnostic logs. A recovered report opens automatically, with Copy report, Share ZIP and Close. Closing marks it handled; the report remains available in Diagnostics. The list also offers game and launcher diagnostic ZIP exports.

## Upstream reference

The implementation follows FireworkSky/tML-Pocket-Launcher at commit `00322cb10c3ecdc8e515004420f2ecffd2f31827`:

- `android/app/src/main/java/app/com/tmlpocket/feature/game/GameCrashReports.kt`
- `CrashDiagnostics.kt`, `LauncherDiagnostics.kt`, `LaunchDiagnostics.kt`
- `ui/launcher/src/features/native/crash-report.tsx` and diagnostic actions

It retains the UUID session journal, stage and first-frame markers, bounded process logs, normal-exit suppression, handled marker, next-launch recovery and allowlisted ZIP packaging. iOS uses native UIKit report and sharing screens. It does not supply Android logcat or Android ApplicationExitInfo.

## Data and lifecycle

`Documents/Logs/game-crashes/<UUID>/` contains session/process metadata, stage, first-frame, exception and exit markers, bounded process logs and `report.log`. The journal retains five session directories. Process stdout/stderr are captured and forwarded without replacing fatal signal handlers. Managed Console writers are restored when the run ends. Each process-log segment is bounded to 512 KiB.

Session metadata includes the game assembly version, launcher identity, iOS version/build, hardware model, GPU, architecture, CPU cores, RAM, screen dimensions/scale and simulator flag. Simulator memory reflects the simulator environment. The report distinguishes requested runtime, actual JIT/JITless backend and JIT availability; startup failures do not claim a backend started successfully. Only selected rendering/runtime/control preferences are included.

A managed failure records its exception. A nonzero return records the return code. If the process disappears without a normal-exit marker, recovery reports **interrupted, cause unknown**: a crash, force quit, restart or memory termination cannot be distinguished from the journal alone. Recovery time is separate from the observed run end. iOS MetricKit diagnostic payloads, when supplied by the OS, are stored separately and attached to exports; their delivery can be delayed and they are not falsely assigned to a particular run.

ZIP exports include diagnostic text, metadata and bounded selected-game logs. They do not recursively archive application data, credentials, game assets, players, worlds or mods. Game logs are attached only when the selected installation matches the report. The export cache keeps four ZIPs. The required PocketUIBridge and frozen engine binaries are unchanged.

## Verification

- `dotnet run --project scripts/test-diagnostics/Diagnostics.csproj`: managed failures, requested/actual backend metadata, interruption recovery, normal/handled suppression, log limits, path validation, retention, export allowlist, saved-data preservation and real macOS stdout/stderr capture.
- `scripts/test-diagnostics-ios/Diagnostics.iOS.csproj`: isolated iOS simulator harness linking the production diagnostics implementation. Verified native and managed output capture, real device metadata, export and restart recovery. A deliberate native `abort()` in this disposable harness was recovered on relaunch with its persisted output.
- Production simulator: seeded a synthetic harness report, verified automatic presentation, Copy action, ZIP share sheet, Close/handled marker, retained report in Diagnostics and launcher export. Inspected both ZIPs and production device metadata. Removed the synthetic report afterward.
- Five installed player/world/required-mod hashes remained unchanged. No user world was launched or modified.
- Debug simulator and device builds passed. The packaged IPA passes `scripts/verify-legacy-baseline.py`.

Real OS MetricKit payload delivery was not forced. Actual CoreCLR JIT gameplay was not launched during this verification; JIT metadata transitions are covered by regression tests, while the real iOS harness used JITless. Physical-device crash recovery remains to be exercised on-device.

## Separate game and launcher exports

The native Diagnostics screen now exposes Refresh, Export game logs, Share latest crash diagnostic ZIP, and Export launcher logs directly, following `LauncherSettingsPage.kt::DiagnosticLogs` at the same upstream commit. Recent logs appear below the actions and can be scrolled. Refresh updates both the preview and available report files.

`GameCrashReports.kt::shareRun/archiveRun` is the reference for game export: `tML-game-<UUID>.zip` always contains `recent-logs.txt`, plus available current-run journal files and bounded selected-game log files. It works before a crash or even before a first launch, with an explicit no-logs snapshot. The separate latest-crash action searches reports excluding normal exits, and shows an onscreen message when no crash report exists.

`LauncherDiagnostics.kt::archive` is the reference for launcher export: `tML-launcher-<UUID>.zip` contains a readable `report.txt` with launcher/version, export time, device details and saved exception or explicit no-crash snapshot. iOS adds `device.json` and available MetricKit payloads, rather than claiming Android WebView/exit-history data. Both actions open native iOS sharing (including Save to Files); neither sends anything automatically.

Verified the two distinct export share sheets in the installed simulator app and inspected their ZIP contents. The isolated iOS harness also asserts current-run session/process log inclusion, separate filename prefix, launcher `report.txt`/`device.json` and latest-crash selection. Existing player/world/bridge hashes remained unchanged.
