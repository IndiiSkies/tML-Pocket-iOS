# Pocket launcher reference

Launcher-only sources retained from Khuraie-based tML-Pocket-iOS commit `95b4588`.
These files are excluded from the active app. See
[integration notes](../../docs/replace-parent-integration.md) for scope and porting.

`ui/launcher` contains the React UI, `ios/app` contains its Swift shell, and
`managed/MobileLauncher.Stores` contains store and Workshop services. The Swift
shell's original native game-host dependencies are intentionally not included.
Preserve LICENSE and THIRD_PARTY_NOTICES.md when reusing these sources.
