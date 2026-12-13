# World generation worker stack

The USB-connected iPhone 13 on iOS 18.3.1 recorded a managed
StackOverflowException in WorldGen.SpreadGrass, alternating the managed On
wrapper and its original body. The worldgen worker failed while the progress
screen remained open.

The modern IL overlay replaces the exact TaskFactory.StartNew(Action<object>,
object) call in WorldGen.CreateNewWorld with a dedicated 16 MiB background
thread. It invokes the same upstream callback/state and returns a Task that
completes or faults with that callback. Recursive terrain logic and On/IL
subscriptions are unchanged. Other task creation sites are untouched. Overlay
schema 4 invalidates the previous cached game overlays. Frozen XR binaries,
assets, saves and mods remain unchanged; older versions without this call site
retain their existing path.

Validation: managed hook suite passed, including callback state, worker thread,
completion and exception propagation; modern game overlay preparation found
and patched the expected call; ios-arm64 build passed; packaged IPA passed
frozen baseline verification. Complete generation on the physical device still
requires a fresh run after installation.

## Retest and interpreter correction

The 02:17 device crash on the named Pocket world generation thread proved the
16 MiB native stack alone was insufficient. Its managed exception was again
SpreadGrass/InWorld. .NET 10 Mono's interpreter allocates a separate fixed
1 MiB evaluation stack (interp-internals.h INTERP_STACK_SIZE).

Schema 5 now adds CLI tail prefixes to safe static by-value forwarding calls
into original bodies: no locals, exception regions, constructors, instance
receivers, pointer or byref arguments are admitted. Recursive original calls
still enter their public hook dispatcher, so subscriptions are preserved. New
unprepared static IL dispatchers use the same forwarding optimization. The
base binaries remain unchanged; only verified overlays are regenerated.

The iOS interpreter fixture completed depth 1,000 (1,001 visits, result
4,032,028), alongside all existing hook composition/removal/generic/constructor
checks. Full physical-device worldgen remains pending a new generation run.

The full modern managed-On runtime overlay also passed explicit checks that
SpreadGrass forwards with tail., its copied original still recursively calls
the hook entry, and CreateNewWorld uses the dedicated worker. The replacement
IPA passed baseline packaging verification and was installed in place on the
USB iPhone (com.ral.tmlpocketios). Unsigned distribution artifact:
`dist/TMLPocket-0.1.27-48-worldgen-interpreter-fix-unsigned.ipa`.

## Loading regression and scope reduction

On physical iPhone PID 5463, the broad schema-5 forwarding optimization stalled
after GlobalProjectile registration. A SIGQUIT diagnostic request did not
produce a safe managed dump: the process quit in Mono's native GC/stack-walk
code. Do not use SIGQUIT again on this build. No new memory-pressure kill was
reported. The GC report alone does not prove the precise corruption cause.

Schema 6 removes broad forwarding changes. Existing On wrappers are optimized
only for WorldGen.SpreadGrass; additional static IL dispatchers qualify only
when the original body directly recurses to its own public entry and the
signature passes the existing safety restrictions. Existing dependency images
are content-addressed and regenerate from original bytes. Hook regression tests
and the explicit full-modern game overlay checks pass. Physical full launch and
world generation remain to be verified after installing the scoped build.

## Physical capture at 03:07

Captured session 8e8e6369-f77a-4d36-96e3-4a042872fe2e from the USB iPhone.
Temporary MONO_INTERPRETER_OPTIONS=-ssa and MONO_VERBOSE_METHOD tracing showed
SpreadGrass initially allocating 160 bytes of locals, then tiering into the
optimizing interpreter. Output stopped during Tile constructor inlining; the
user confirmed worldgen frozen. There was no new managed exception in that
session at capture time. The temporary global option is not part of the IPA.

Schema 7 sets NoInlining on six actual Tile/Tilemap accessors called by the
recursive original. No terrain IL, recursion limit, order, or hook dispatch
is changed. This limits expansion of instrumented struct helpers in recursive
frames. Full-modern overlay verification asserts the inline barriers and
preserved recursive hook entry. Managed tests and device build passed.
Physical generation through completion is still required before claiming a fix.

## Monitoring and console backpressure

Session 2f976811-398a-43ee-9125-ff05504d26c5 on the physical iPhone reached grass
at 03:15 and then produced no additional diagnostic output. The versioned Worlds
folder was empty. No world save is claimed. A host regression reproduced a
separate defect in PocketProcessCapture: forwarding captured bytes to an
undrained inherited console blocks capture and managed game log calls.

The correction records bytes before mirroring and makes inherited console
mirroring nonblocking through System.Native's fixed-signature fcntl shim,
avoiding Apple's variadic arm64 ABI. Console overflow can drop mirrored bytes;
the diagnostic capture remains complete. Original nonblocking modes are restored
on disposal. scripts/test-process-capture/run.py verifies completion and all
2,097,408 managed/native characters with both console pipes deliberately unread.
This reproduced defect may explain diagnostic-run stalls, but the physical
worldgen result must still be verified after updating the capture code.

The follow-up capture-safe run (7f49a621-f256-4799-91f9-d37e870722ad) stalled
at grass with verbose native compiler output ending mid-line during dominance
frontier tracing. No new StackOverflowException or saved world was recorded.
The original-console fix alone was insufficient: a native runtime logger can
hold a runtime lock needed by the managed capture reader and fill its capture
pipe. The pipe's write end is now nonblocking too. Under pressure, native
logging is best effort; all managed diagnostic entries and accepted native
bytes remain captured. The regression test deliberately blocks the reader
while writing 4 MiB and verifies the writer returns without waiting. Test
output recorded 1,048,832 managed characters and 69,632 accepted native bytes,
plus a separate blocked-reader case, all accepted output preserved.
Temporary compiler tracing is disabled for the next actual worldgen test.
