# Preview Dev JIT (macOS)

A separate, native macOS companion for the private `com.ral.tmlpocketios` development build (also supports legacy `com.ralaunch.tmltest`). The released Ather2D companion and IPAs are unchanged. Release AltServer activation is a separate integration; this tool does not implement or replace it.

Requires macOS 13+, full Xcode selected with `xcode-select`, and a trusted iPhone/iPad with Developer Mode enabled. Connect and unlock the device by USB. Python and LLDB come from Xcode; no pip packages are required.

1. Open **Preview Dev JIT.app** and select the device.
2. Click **Enable Dev JIT**. It opens Preview without terminating an existing game, attaches, and continues after attachment has actually completed.
3. Wait for **JIT enabled**. Select **JIT** in the iPhone launcher and play.
4. Keep the Mac companion open and connected. First game launch currently needs about 22 seconds of executable-memory authorization over USB.

The bundle contains matching symbols for the development build used to create it. For a different build, choose its matching `.app` or `.ipa`; this does not install that build. The phone must already have the development app installed with debugger attachment allowed. Public release apps are intentionally rejected.

**Disconnect Dev JIT** detaches LLDB after confirmation. Save & Exit before disconnecting or closing the companion. Reconnect before starting a new JIT game. If attachment fails, the bridge attempts to resume the suspended launcher.

Memory-resource stops appear as **Game paused** with the debugger log and a **Resume Test** action. Resuming does not raise the iOS memory limit or fix memory pressure. The current iPhone 13 test has reached a 2,348 MB memory limit; runtime memory budgeting still needs work.

Build from the repository root:

```
python3 dev-jit-companion/build.py
```

This produces an ad-hoc-signed universal Apple Silicon/Intel app and ZIP under `.artifacts/dev-jit-companion`. It is a private development artifact, not a notarized release. The default build bundles symbols from `.artifacts/dev-jit-current/Payload/RotatingArtLauncher.iOS.app`; override with `--app /path/to/matching.app`. Use Release configuration for the iOS launcher so Mono/JITless does not inherit managed-debugger overhead. Development JIT uses native LLDB attachment and a development provisioning profile; it does not require a Debug configuration of the Mono launcher.

Run bridge checks with `python3 -m unittest discover -s dev-jit-companion -p 'test_*.py'`.

Development signing must include `get-task-allow=true` (DevJitEntitlements.plist)
and a development profile that permits it. The iOS package must include CoreCLR
(`RALIncludeJit=true`). A JITless-only diagnostic IPA cannot gain the backend by
attaching a debugger. Modern tML still uses JITless; JIT currently supports Legacy.
