using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace RotatingArtLauncher;

internal sealed class GameLoadContext(string directory, bool terrariaCompatibility, string? terrariaAotPath, bool tModLoader, string? selectedAssembly = null, Func<byte[],byte[]>? ilPreparer = null, string? ilPreparationVersion = null) : AssemblyLoadContext
{
    private readonly string imageScope = tModLoader ? ImageHash(GameIlOverlay.Select(selectedAssembly ?? Path.Combine(directory, File.Exists(Path.Combine(directory,"tModLoader.dll")) ? "tModLoader.dll" : "tModLoader.Legacy.exe"))) : "";
    public Assembly? EmbeddedLibraryOwner { get; set; }

    private static string ImageHash(string path)
    {
        using var input = File.OpenRead(path);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input));
    }

    public Assembly? ResolveBundledDependency(AssemblyLoadContext _, AssemblyName name) =>
        name.Name is { Length: > 0 } simpleName ? LoadGameAssembly(simpleName) : null;

    public IntPtr ResolveBundledNativeLibrary(Assembly _, string name) => LoadUnmanagedDll(name);

    public Assembly LoadSessionAssembly(string path)
    {
        if (!tModLoader) return LoadFromAssemblyPath(path);
        var imageName=Path.GetFileName(path);
        var simpleName=Path.GetFileNameWithoutExtension(path);
        path=GameIlOverlay.Select(path);
        if(ilPreparer!=null&&File.Exists(Path.Combine(directory,".pocket-il-hooks.json"))&&simpleName is not ("tModLoader" or "tModLoader.Legacy" or "ManagedILHooks" or "LegacyTextureStreaming" or "TerrariaHooks")&&!simpleName.StartsWith("MonoMod",StringComparison.Ordinal)&&!simpleName.StartsWith("Mono.Cecil",StringComparison.Ordinal)&&!simpleName.StartsWith(".pocket-",StringComparison.Ordinal)) {
            path=GamePreparedImages.Select(path,imageScope,ilPreparer,ilPreparationVersion??"1");
        }
        // Mono caches mapped images by path even across load contexts. Activation
        // replaces files at the same Games/tModLoader paths, so each distinct
        // image needs an immutable loading path. Keep its directory unchanged
        // for upstream relative resource/library lookups.
        var hash = ImageHash(path);
        // Scope shared dependencies to the selected engine too: identical FNA
        // bytes may need to bind a different ReLogic API in another release.
        var image = Path.Combine(Path.GetDirectoryName(path)!, ".pocket-load-" + imageScope + "-" + hash + "-" + imageName);
        if (!File.Exists(image)) File.Copy(path, image);
        if (ImageHash(image) != hash)
            throw new IOException("The runtime image cache differs from the selected release. Reinstall this version.");
        return LoadFromAssemblyPath(image);
    }

    public void PreloadGameDependencies()
    {
        // These libraries retain the same desktop assembly identity across
        // incompatible Terraria families. Bind the selected files into this
        // context before reflection inspects Main and Mono considers an older
        // session's assembly as a fallback.
        foreach (var name in new[] { "FNA", "ReLogic" })
            _ = LoadGameAssembly(name) ?? throw new FileNotFoundException("Selected game dependency is missing: " + name);
    }

    public void EndIlSession()
    {
        var helper=Assemblies.FirstOrDefault(a=>a.GetName().Name=="ManagedILHooks");
        helper?.GetType("PocketRuntime.ManagedILHooks")?.GetMethod("EndSession")?.Invoke(null,null);
    }

    public void ConfigureGameResolver(Assembly game)
    {
        // Desktop tML installs an AppDomain-wide resolver that assumes exactly
        // one copy of each game library exists. The launcher owns resolution
        // across engine sessions and has already preloaded the selected files.
        if (ilPreparer is not null && File.Exists(Path.Combine(directory, ".pocket-il-hooks.json")))
        {
            Func<byte[], byte[]> prepareMod = bytes =>
                GamePreparedImages.PrepareMod(directory, imageScope, ilPreparationVersion ?? "1", bytes, ilPreparer);
            LoadFromAssemblyName(new AssemblyName("ManagedILHooks")).GetType("PocketRuntime.ManagedILHooks", true)!
                .GetProperty("AssemblyPreparer")!.SetValue(null, prepareMod);
        }
        GameSharedDependencies.Bind(game);
        var type = game.GetType("Terraria.ModLoader.Core.AssemblyResolving");
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var initialized = type?.GetField("init", flags);
        if (initialized?.FieldType == typeof(bool)) initialized.SetValue(null, true);
        // Also remove cached handlers if a module initializer ran before this
        // point. Remove only this game's known resolver delegates.
        var closures = type?.GetNestedType("<>c", BindingFlags.Public | BindingFlags.NonPublic);
        if (closures != null)
            foreach (var field in closures.GetFields(flags).Where(f => f.FieldType == typeof(ResolveEventHandler)))
                if (field.GetValue(null) is ResolveEventHandler handler)
                    AppDomain.CurrentDomain.AssemblyResolve -= handler;
    }

    protected override Assembly? Load(AssemblyName name)
    {
        if (name.Name is not { Length: > 0 } simpleName ||
            simpleName != Path.GetFileName(simpleName) || simpleName is "." or "..")
            return null;

        if (terrariaCompatibility && simpleName == "Newtonsoft.Json")
            return typeof(Newtonsoft.Json.JsonConvert).Assembly;

        // Keep framework types shared with the host and resolve game libraries locally.
        if (simpleName is "mscorlib" or "netstandard" or "System" ||
            simpleName.StartsWith("System.", StringComparison.Ordinal) ||
            simpleName.StartsWith("Microsoft.Win32.", StringComparison.Ordinal))
        {
            try
            {
                return Default.LoadFromAssemblyName(name);
            }
            catch (FileNotFoundException)
            {
                // Some games carry framework-adjacent NuGet dependencies.
            }
        }

        return LoadGameAssembly(simpleName);
    }

    // Desktop titles sometimes load embedded dependencies with Assembly.Load(byte[]).
    // Mono gives those assemblies an isolated context, which still needs the game's libraries.
    public Assembly? ResolveEmbeddedDependency(object? sender, ResolveEventArgs args)
    {
        var simpleName = new AssemblyName(args.Name).Name;
        // FNA resolves XNB reader types by assembly name, including on worker threads.
        if (simpleName == "FNA" || ((terrariaCompatibility || tModLoader) && simpleName == "ReLogic"))
            return LoadGameAssembly(simpleName);

        // A mod's collectible context can request tModLoader's own libraries.
        // Mono sometimes reports CoreLib as the requester during metadata inspection.
        if (tModLoader && simpleName is not null)
            return LoadGameAssembly(simpleName);

        if (args.RequestingAssembly is not { Location.Length: 0 } requesting ||
            GetLoadContext(requesting) == Default)
            return null;

        return simpleName is null ? null : LoadGameAssembly(simpleName);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The project copies the .NET libraries for external games.")]
    private Assembly? LoadGameAssembly(string simpleName)
    {
        if (simpleName != Path.GetFileName(simpleName) || simpleName is "." or "..")
            return null;
        var loaded = Assemblies.FirstOrDefault(assembly => assembly.GetName().Name == simpleName);
        if (loaded is not null)
            return loaded;

        if (terrariaAotPath is not null)
        {
            var bundled = Path.Combine(Path.GetDirectoryName(terrariaAotPath)!, simpleName + ".dll");
            if (File.Exists(bundled))
                return Default.LoadFromAssemblyPath(bundled);
        }

        var path = Path.Combine(directory, simpleName + ".dll");
        if (File.Exists(path) || (tModLoader && simpleName=="ManagedILHooks" && File.Exists(Path.Combine(directory,".pocket-il-hooks.json"))))
        {
#if RAL_CORECLR_HOST
            // The frozen OSX Steamworks binding is pure IL in an AMD64 PE32+
            // container. Mono tolerates that header on ARM64; CoreCLR checks it.
            // Adapt only this unsigned IL image in memory, preserving the archive.
            if (simpleName == "Steamworks.NET" &&
                Path.GetFileName(selectedAssembly ?? Path.Combine(directory, File.Exists(Path.Combine(directory, "tModLoader.dll")) ? "tModLoader.dll" : "tModLoader.Legacy.exe"))
                    .Equals("tModLoader.Legacy.exe", StringComparison.OrdinalIgnoreCase))
                return LoadLegacySteamworks(path);
#endif
            return LoadSessionAssembly(path);
        }

        if (tModLoader)
            return FindTModLoaderDependency(simpleName);

        // Terraria's desktop resolver uses Assembly.Load(byte[]), which isolates
        // dependencies. Load its embedded libraries in the game context instead.
        if (EmbeddedLibraryOwner is not { } owner)
            return null;

        var resource = owner.GetManifestResourceNames().FirstOrDefault(name =>
            name.StartsWith("Terraria.Libraries.", StringComparison.Ordinal) &&
            name.EndsWith("." + simpleName + ".dll", StringComparison.OrdinalIgnoreCase));
        if (resource is null)
            return null;
        using var embedded = owner.GetManifestResourceStream(resource);
        return embedded is null ? null : LoadFromStream(embedded);
    }

#if RAL_CORECLR_HOST
    private Assembly LoadLegacySteamworks(string path)
    {
        var image = File.ReadAllBytes(path);
        using var original = new MemoryStream(image, writable: false);
        using var pe = new System.Reflection.PortableExecutable.PEReader(original);
        var headers = pe.PEHeaders;
        var clr = headers.CorHeader;
        if (headers.CoffHeader.Machine != System.Reflection.PortableExecutable.Machine.Amd64 ||
            headers.PEHeader?.Magic != System.Reflection.PortableExecutable.PEMagic.PE32Plus ||
            clr is null || clr.Flags != System.Reflection.PortableExecutable.CorFlags.ILOnly ||
            clr.ManagedNativeHeaderDirectory.Size != 0 || clr.StrongNameSignatureDirectory.Size != 0)
            throw new BadImageFormatException("The Legacy Steamworks binding is not the expected unsigned IL-only image.");
        var offset = BitConverter.ToInt32(image, 0x3c) + 4;
        image[offset] = 0x64;
        image[offset + 1] = 0xaa; // ARM64 PE32+; the managed IL is unchanged.
        using var adapted = new MemoryStream(image, writable: false);
        return LoadFromStream(adapted);
    }
#endif

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "tModLoader dependencies are imported at runtime.")]
    private Assembly? FindTModLoaderDependency(string simpleName)
    {
        var libraries = Path.Combine(directory, "Libraries");
        if (!Directory.Exists(libraries))
            return null;

        var matches = Directory.EnumerateFiles(libraries, simpleName + ".dll", SearchOption.AllDirectories)
            .Where(path => !Path.GetRelativePath(libraries, path).Split(Path.DirectorySeparatorChar)
                .Any(part => part is "Native" or "runtimes" or "BuildHost-netcore" or "BuildHost-net472"))
            .ToArray();
        return matches.Length switch
        {
            0 => null,
            1 => LoadSessionAssembly(matches[0]),
            _ => throw new InvalidOperationException($"Multiple copies of tModLoader dependency {simpleName}.")
        };
    }

    protected override IntPtr LoadUnmanagedDll(string name)
    {
        return name switch
        {
            "__Internal" or "SDL3" or "FNA3D" or "FAudio" or "theorafile" or "libtheorafile" => NativeLibrary.GetMainProgramHandle(),
            _ => IntPtr.Zero
        };
    }
}
