# HERO's Mod interaction diagnosis — December 12, 2026

The user's connected iPhone 13 (iOS 18.3.1, 4 GB class) reports crashes while
interacting with HERO's Mod and a nonfunctional collapse arrow. These are not yet
confirmed to have a single cause.

## Device evidence

Artifacts are under `.artifacts/device-diagnostics/heros-interaction/`.
JetsamEvent-2026-12-12-150633.ips records per-process-limit kills for PIDs 7838,
8175, 8407 and 8523. At a 16,384-byte page size their reported footprints were
2,098.0, 2,104.38, 2,098.78 and 2,098.0 MiB. Their corresponding game journals
contain no managed exception. The separate 14:27 crash is a background
process-exit watchdog, with a native stack in assembly resolution/metadata;
its game log stops at preparation of Microsoft.CodeAnalysis. It is not proof
that HERO's Mod itself threw an exception.

Source inspection of the actual HERO's Mod 0.4.18 DLL shows its UIView click
handler requires raw FNA mouse down then up. The collapse arrow's own handler
exists and toggles Collapsed. The launcher profile on this phone contains
Pocket controls and Runtime=Automatic, with no Pointer override: Aim only is
therefore the current launcher default. That mode suppresses ordinary gameplay
pointer clicks except HUD regions. Whether the user is using touch or a mouse
is still pending, so the collapse-button diagnosis is provisional.

## Prepared dependency cache mitigation

GameLoadContext previously regenerated IL dispatch for every dependency load,
even if the content-addressed prepared image was already on disk. This can
allocate a large Cecil graph on the interaction/loading thread in a world
already near its memory limit.

GamePreparedImages now stores an atomic integrity-checked cache keyed by original
source hash, selected runtime image hash and preparation-module version. Cache
hits stream-verify the prepared image and avoid the rewrite. Source, generator
or runtime changes invalidate it. Corrupt cache images are rejected. Compiler
libraries are prepared before GameRuntime starts and the temporary managed
preparation graph is collected there, without loading compiler assemblies into
the game, changing the mod, removing IL hooks or altering assets/graphics.
Native/runtime-specific and compiler resource-satellite copies are excluded
from prewarming, matching dependency selection.

Tests passed: cache reuse, source/runtime invalidation, corruption rejection,
prewarm reuse/exclusion; existing legacy/modern load-context compatibility tests;
actual Microsoft.CodeAnalysis.dll preparation (2,988,856 -> 10,671,616 bytes);
ios-arm64 build and frozen-baseline IPA packaging. This is a mitigation, not yet
proof that all HERO interactions fit the device memory budget.

## Physical test pending

Installed `dist/TMLPocket-0.1.27-48-heros-cache-diagnostics.ipa` in place, preserving
all app data. Launched with --ral-memory-trace (not verbose compiler tracing).
Console log: `/tmp/pocket-heros-memory-live.log`; exec session 32466 if alive.
User was asked to load a world and reply loaded before touching HERO, to record
baseline memory and then the triggering interaction. Pointer/input-device answer
is still pending. No current live-world restart should occur without checking.

## Follow-up run 5d6fd31f (23:43)

The user clarified this termination happened on the black world-entry screen,
before touching HERO. Unified logging was retrieved through the paired network
device (idevicesyslog -n), not stdout: RAL_LogMemory writes os_log. The filtered
trace is native-memory-trace.log under the diagnosis artifacts. Final sample:
footprint 2,084 MiB, headroom 13 MiB, managed 620 MiB, Metal allocations 1,269 MiB.
The process exited via signal 9. The cache mitigation was therefore insufficient;
world-entry texture residency is the dominant measured load. No new managed
exception was captured. Do not describe this run as a HERO click exception.

## Modern texture-streaming candidate

Modern preparation previously called PatchFna with legacy=false, omitting the
existing XR deferred vanilla XNB upload path. A separate source-verified FNA
overlay now adds that mechanism for modern tML only, via IL manifest schema 8.
The original FNA file and immutable Legacy runtime remain unchanged. The modern
adapter handles metadata-only Name in modern FNA and skips native disposal for
unmaterialized/transferred handles while still clearing its callback and running
base resource disposal. It uses ModernVanillaTextures<T> in the nonfrozen managed
helper, preserving dimensions, mip count and effective surface-format metadata
(including the exact upstream DXT-to-Color hardware fallback), upload/adoption,
ownership and embedded font offsets. Pixel data is read through upstream FNA
when first needed, without recompression.

Passed tests: structural streaming overlay on actual modern FNA, unchanged
source hash; helper lazy upload, mip skipping, metadata, DXT hardware fallback,
ownership, embedded-font cases; existing legacy vanilla helper tests; managed
hook regression and image-cache regression; ios-arm64 compilation. Candidate
still requires physical measurement and successful world entry. Compiler tracing
remains off; memory sampling remains available through --ral-memory-trace.

ReLogic XNB compatibility: its InternalContentManager calls ReadAsset with the
placeholder name XnaAsset and reuses a private stream. Modern streaming captures
the FileStream filename and reopens it independently through the original FNA
XNB decoder at the recorded texture payload offset. Unknown non-file streams
fall back before consuming bytes. A regression test closes the original stream
before upload and verifies the embedded payload is still decoded correctly.
