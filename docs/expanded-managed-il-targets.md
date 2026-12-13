# Expanded managed IL targets

The managed IL path now prepares typed dispatch for managed methods that do not have a HookGen/On dispatcher. It covers instance and static constructors, generic methods, generic declaring types, value-type receivers, and ordinary unprepared methods in the game, mod images, and ordinary managed dependencies loaded through the launcher.

The game is rewritten into a verified overlay before it loads. Dependencies use immutable images beside their source files. Modern tML's mod-image loader passes assembly bytes through preparation before loading them; the legacy overlay forwards its existing mod-loader call through the same preparation and then uses the unchanged archived loader. Mod packages, base runtime binaries, saves, and required PocketUIBridge are not rewritten. PDBs for rewritten mod images are omitted rather than attaching mismatched original symbols.

Each new target gets a typed delegate field and a private copy of its complete original body. A null field calls the original directly. Constructors retain their allocation path, base/this constructor call, field initializers, exception regions, optional/default parameter constants, marshaling metadata and readonly assignments. Value-type receivers are passed by reference. Generic delegate signatures and constraints are mapped separately for declaring-type and method arguments.

Closed generic hooks affect their selected instantiation. Open subscriptions are retained as patterns, update previously registered matching instantiations, and apply when another matching instantiation is first called. Registration runs outside type initializers so a failed manipulator does not permanently poison a generated generic dispatch type. Removing the hook restores the original path. Existing On dispatchers and their hook chains remain in use.

Generated MonoMod assemblies resolve dependencies through the target assembly's load context. That scoped resolver stays available for generated code and is detached at session teardown, avoiding accidental binding to a host or earlier-session mod. Verified game/detour overlays can be reused for helper-only updates.

The runtime manifest is schema 3. Preparation skips HookGen and MonoMod/Cecil/bridge infrastructure, preserving those existing implementations. Framework assemblies already loaded by iOS/.NET, native methods without managed bodies, varargs, byref-return targets, and ref-struct receivers remain outside this preload mechanism. Supporting those would require a different runtime-level mechanism; this patch does not pretend native detours are available under JITless. Existing unsupported legacy subscriptions retain the warning-only fallback.

## Validation

Desktop tests exercise class/base/static constructors, readonly fields, generic constructors, closed and open generic methods, generic type arguments and type-token operands, structs, composition/removal, and recovery after a future generic instantiation encounters a failing manipulator. Existing On-hook coexistence and direct ILHook lifecycle tests remain in the suite.

Native simulator interpreter probes exercise both modern and archived legacy MonoMod. They verify constructor and static-constructor edits, unprepared methods, future generic instantiations, removal and failed-hook recovery, alongside the original IL composition and On-hook tests. Physical-device mod execution remains untested.

The installed 2026.3.3.0 simulator game passed a temporary mod that patched its own readonly-field constructor, ordinary method and open generic method (including string and int instantiations), Terraria's `Utils.Clamp<int>`, and the prior `Player.ChatColor` IL/On coexistence case. Every edit was removed and original behavior checked. HERO's Mod 0.4.18 and PocketUIBridge completed loading, and the game exited normally to the launcher. The temporary probe was removed and the original enabled list restored. All five recorded save/required-bridge hashes and the prior base-game hash were preserved.

The full test caught and fixed two regressions before packaging: missing copied optional-parameter constant metadata during JSON reflection, and generated Cecil assemblies resolving mod types outside their isolated load context. Native reflection and isolated-context probes cover those cases.
