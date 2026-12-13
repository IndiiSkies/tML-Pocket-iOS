# Worldgen debugging checkpoint — 2026-12-12, 03:35 EST

User requested stopping tonight and resuming tomorrow. Do not restart or reinstall
before reading the final session: a live generation was left running intact.

## Physical device and current run

- USB iPhone 13 / iOS 18.3.1; device ID 2D835E3A-99A5-519B-A178-3FD0DFC56192.
- Developer test app com.ral.tmlpocketios, v0.1.27/build 48; separate from the
  Sideloadly-suffixed app. Preserve both apps' data.
- Installed signed artifact: dist/TMLPocket-0.1.27-48-worldgen-capture-pipes.ipa.
  Unsigned counterpart exists with -unsigned.ipa suffix.
- Current journal: Documents/Logs/game-crashes/36e2b6b8-d5db-4f82-9f9b-68fa29c1f35f/.
- World "Tributary of Laughter", seed 149413806, 4200x1200, normal, corruption,
  started at 03:34:47. Latest capture at 03:35 showed "Making random holes".
- Mod loading completed successfully with HERO's Mod 0.4.18 and PocketUIBridge 1.0.
- No completion/save verified at pause; Documents/tModLoader-2026.3.3.0/Worlds
  listed 0 files at 03:35. Read it again before drawing conclusions tomorrow.
- Captured log: .artifacts/device-diagnostics/worldgen-monitored/nativepipe-game-process.log.
- Continuous console: /tmp/pocket-nativepipe-live.log, exec session 86387 if alive.
  Do not send SIGQUIT: a previous dump attempt terminated the app.

## Findings and changes

1. Original physical failures were StackOverflowException in recursive SpreadGrass.
   A dedicated 16 MiB native worker alone did not fix Mono's separate 1 MiB eval stack.
2. Broad tail forwarding regressed loading; scope was reduced. Overlay schema 7
   currently retains safe static recursive forwarding and NoInlining barriers on
   six actual Tile/Tilemap accessors used by SpreadGrass. Terrain IL/limits and
   recursive hook entry remain unchanged; frozen baseline binaries unchanged.
3. Verbose compiler tracing used for diagnosis caused/triggered stalls around grass.
   It is OFF in this run. No temporary MONO_INTERPRETER_OPTIONS flags are enabled.
4. PocketProcessCapture had two independently reproduced blocking hazards:
   mirroring to an undrained inherited console, and native writes into a full
   capture pipe while the managed reader cannot run. Both write paths are now
   nonblocking. Native log overflow is best effort; all managed log entries and
   accepted native bytes are preserved. Uses libSystem.Native fixed-signature
   fcntl shims (direct variadic fcntl P/Invoke is wrong on Apple arm64).

## Validation and next step

- scripts/test-process-capture/run.py passes with undrained console pipes and a
  deliberately blocked capture reader; verifies accepted output and mode restoration.
- Managed On/IL composition, constructors/generics and explicit full-modern overlay
  verification passed. ios-arm64 build passed; latest IPA passed frozen baseline
  and <=300 MB packaging checks (about 51.6 MB, download-only).
- The upstream SpreadGrass IL in a simplified tile fixture completed 1001 tiles
  under the simulator interpreter. That is NOT equivalent to actual physical
  worldgen completion. Physical probe project arm64 linking was not completed.
- First action tomorrow: copy current journal game-process.log and exception.log
  if present, and list the versioned Worlds folder. Look for all generation passes,
  save completion, and a nonempty .wld/.twld pair; copy/inspect read-only if present.
- Do not claim resolved until actual generation and save are confirmed. If it still
  fails, use the final untraced run's evidence, not old verbose-tracing stalls.
- Preserve saves, mods, installed games, old IPAs and the immutable XR43 baseline.
