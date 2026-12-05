using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using MonoMod.Core.Platforms;
using MonoMod.Utils;

namespace MobileLauncher.Ios;

/// <summary>
/// Initializes iOS native library resolution (@rpath/lib*.dylib in Frameworks/) and installs
/// our W^X-safe MonoMod PlatformTriple before any detour is created.
/// </summary>
public static class IosPlatformSetup
{
    private static int _initialized;

    public static void Initialize()
    {
        if (Interlocked.Exchange(ref _initialized, 1) != 0)
        {
            return;
        }

        AssemblyLoadContext.Default.ResolvingUnmanagedDll += ResolveIosNativeLibrary;
        ConfigureMonoModForIos();
        Console.WriteLine(
            $"[MobileLauncher.Ios] Platform setup complete: " +
            $"runtime={RuntimeInformation.FrameworkDescription}, " +
            $"arch={RuntimeInformation.ProcessArchitecture}, " +
            $"jit={(NativeIosMonoMod.IsJitEnabled() != 0 ? "enabled" : "disabled")}");
    }

    private static IntPtr ResolveIosNativeLibrary(Assembly assembly, string libraryName)
    {
        if (string.IsNullOrWhiteSpace(libraryName))
        {
            return IntPtr.Zero;
        }

        string stem = NormalizeLibraryStem(libraryName);
        string[] candidates =
        {
            $"@rpath/lib{stem}.dylib",
            $"@executable_path/Frameworks/lib{stem}.dylib",
            $"lib{stem}.dylib",
            libraryName
        };

        foreach (string candidate in candidates)
        {
            if (NativeLibrary.TryLoad(candidate, out IntPtr handle))
            {
                return handle;
            }
        }

        return IntPtr.Zero;
    }

    private static string NormalizeLibraryStem(string libraryName)
    {
        string name = Path.GetFileName(libraryName);
        if (name.EndsWith(".dylib", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^6];
        }
        else if (name.EndsWith(".so", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^3];
        }
        else if (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        if (name.StartsWith("lib", StringComparison.Ordinal))
        {
            name = name[3..];
        }

        // Map common FNA/tML aliases to our bundled iOS Frameworks dylibs.
        return name switch
        {
            "SDL2_compat" => "SDL2",
            "FNA3D_sdl3" => "FNA3D",
            "FAudio_sdl3" => "FAudio",
            _ => name
        };
    }

    private static void ConfigureMonoModForIos()
    {
        // Trigger lazy detection first so platInitState=1 and DetectPlatformInfo() cannot
        // overwrite our iOS/ARM64 overrides (uname().machine is "iPhone..." -> Unknown).
        _ = PlatformDetection.OS;
        _ = PlatformDetection.Architecture;
        _ = PlatformDetection.Runtime;
        ForcePlatformDetectionField("arch", ArchitectureKind.Arm64);
        ForcePlatformDetectionField("os", OSKind.OSX);
        ForcePlatformDetectionField("platInitState", 1);

        var system = new IosSystem();
        var arch = PlatformTriple.CreateCurrentArchitecture(system);
        var runtime = PlatformTriple.CreateCurrentRuntime(system, arch);
        PlatformTriple.SetPlatformTriple(new PlatformTriple(arch, system, runtime));
        Console.WriteLine(
            $"[MobileLauncher.Ios] Installed MonoMod PlatformTriple: " +
            $"sys={system.GetType().Name}, arch={arch.GetType().Name}, rt={runtime.GetType().Name}");
    }

    private static void ForcePlatformDetectionField<T>(string fieldName, T value)
    {
        var field = typeof(PlatformDetection).GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Static);
        if (field is not null && field.FieldType == typeof(T))
        {
            field.SetValue(null, value);
        }
    }
}
