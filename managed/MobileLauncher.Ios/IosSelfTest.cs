using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MonoMod.RuntimeDetour;

namespace MobileLauncher.Ios;

/// <summary>
/// Vertical-slice self-test invoked from the iOS PoC UI to verify CoreCLR, JIT,
/// C bridge, MonoMod ARM64 detouring, SDL3/SDL2-compat, and FNA3D Metal on real hardware
/// before importing game files.
/// </summary>
public static class IosSelfTest
{
    public static int Run()
    {
        int failures = 0;
        Console.WriteLine("=== tML Pocket iOS Vertical-Slice Self-Test ===");

        // 1. Runtime & JIT
        bool jit = NativeIosMonoMod.IsJitEnabled() != 0;
        Console.WriteLine(
            $"[INFO] Framework={RuntimeInformation.FrameworkDescription} " +
            $"OS={RuntimeInformation.OSDescription} " +
            $"Arch={RuntimeInformation.ProcessArchitecture} " +
            $"JIT={(jit ? "ACTIVE" : "INACTIVE")} " +
            $"InterpMode={Environment.GetEnvironmentVariable("DOTNET_InterpMode") ?? "<default>"}");

        // 2. Native C Bridge
        try
        {
            long packed = BridgeGetDisplaySize();
            int w = (int)(packed >> 32);
            int h = (int)(packed & uint.MaxValue);
            int thermal = BridgeGetThermalPressure();
            int pssKiB = BridgeRecentProcessPssKiB();
            Console.WriteLine($"[PASS] Native bridge: display={w}x{h}, thermal={thermal}, footprint={pssKiB / 1024} MiB");
        }
        catch (Exception ex)
        {
            failures++;
            Console.Error.WriteLine($"[FAIL] Native bridge: {ex}");
        }

        // 3. MonoMod ARM64 Detouring via IosSystem
        try
        {
            int before = TargetMethod(20);
            if (before != 21)
            {
                throw new InvalidOperationException($"Unexpected baseline return {before}");
            }

            var targetInfo = typeof(IosSelfTest).GetMethod(
                nameof(TargetMethod),
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;

            using (new Hook(targetInfo, (Func<Func<int, int>, int, int>)((orig, x) => orig(x) + 100)))
            {
                int hooked = TargetMethod(20);
                if (hooked != 121)
                {
                    throw new InvalidOperationException($"Hook returned {hooked}, expected 121");
                }
            }

            int after = TargetMethod(20);
            if (after != 21)
            {
                throw new InvalidOperationException($"Unhooked return {after}, expected 21");
            }

            Console.WriteLine("[PASS] MonoMod IosSystem hook: baseline=21 -> hooked=121 -> restored=21");
        }
        catch (Exception ex)
        {
            failures++;
            Console.Error.WriteLine($"[FAIL] MonoMod IosSystem hook: {ex}");
        }

        // 4. SDL3 + SDL2-compat probe
        bool sdlInitialized = false;
        try
        {
            SdlSetMainReady();
            int rc = SdlInit(0x00000020u | 0x00000010u); // SDL_INIT_VIDEO | SDL_INIT_AUDIO
            if (rc != 0)
            {
                string err = Marshal.PtrToStringUTF8(SdlGetError()) ?? "unknown";
                throw new InvalidOperationException($"SDL_Init failed ({rc}): {err}");
            }

            sdlInitialized = true;
            string video = Marshal.PtrToStringUTF8(SdlGetCurrentVideoDriver()) ?? "<null>";
            string audio = Marshal.PtrToStringUTF8(SdlGetCurrentAudioDriver()) ?? "<null>";
            Console.WriteLine($"[PASS] SDL2-compat/SDL3 init: video={video}, audio={audio}");
        }
        catch (Exception ex)
        {
            failures++;
            Console.Error.WriteLine($"[FAIL] SDL2-compat/SDL3 init: {ex}");
        }

        // 5. FNA3D Metal library & driver probe
        try
        {
            uint linked = Fna3dLinkedVersion();
            uint major = linked / 10000;
            uint minor = (linked % 10000) / 100;
            uint patch = linked % 100;
            uint attrs = Fna3dPrepareWindowAttributes();
            Console.WriteLine($"[PASS] FNA3D loaded: version={major}.{minor}.{patch}, windowAttrs=0x{attrs:X}");

            IntPtr win = SdlCreateWindow("tMLPocketSelfTest", 0, 0, 640, 360, attrs | 0x00000008u); // SDL_WINDOW_HIDDEN
            if (win != IntPtr.Zero)
            {
                var pp = new Fna3dPresentationParameters
                {
                    BackBufferWidth = 640,
                    BackBufferHeight = 360,
                    BackBufferFormat = 0, // Color
                    MultiSampleCount = 0,
                    DeviceWindowHandle = win,
                    IsFullScreen = 1,
                    DepthStencilFormat = 2, // Depth24Stencil8
                    PresentationInterval = 1,
                    DisplayOrientation = 0,
                    RenderTargetUsage = 0
                };
                IntPtr dev = Fna3dCreateDevice(ref pp, 0);
                if (dev == IntPtr.Zero)
                {
                    throw new InvalidOperationException("FNA3D_CreateDevice returned null (Metal/SDL_GPU init failed)");
                }

                Console.WriteLine($"[PASS] FNA3D Metal device created: 0x{dev.ToInt64():X}");
                Fna3dDestroyDevice(dev);
                SdlDestroyWindow(win);
            }
            else
            {
                string err = Marshal.PtrToStringUTF8(SdlGetError()) ?? "unknown";
                throw new InvalidOperationException($"SDL_CreateWindow failed: {err}");
            }
        }
        catch (Exception ex)
        {
            failures++;
            Console.Error.WriteLine($"[FAIL] FNA3D Metal probe: {ex}");
        }
        finally
        {
            if (sdlInitialized)
            {
                // Leave SDL cleanly shut down so a subsequent tModLoader launch initializes fresh.
                SdlQuit();
            }
        }

        // 6. FAudio library load probe
        try
        {
            uint faudioVer = FAudioLinkedVersion();
            Console.WriteLine($"[PASS] FAudio loaded: version={faudioVer}");
        }
        catch (Exception ex)
        {
            failures++;
            Console.Error.WriteLine($"[FAIL] FAudio probe: {ex}");
        }

        Console.WriteLine(failures == 0
            ? "=== SELF-TEST PASSED (0 failures) ==="
            : $"=== SELF-TEST FINISHED ({failures} failure(s)) ===");
        return failures == 0 ? 0 : 1;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int TargetMethod(int value) => value + 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct Fna3dPresentationParameters
    {
        public int BackBufferWidth;
        public int BackBufferHeight;
        public int BackBufferFormat;
        public int MultiSampleCount;
        public IntPtr DeviceWindowHandle;
        public byte IsFullScreen;
        public int DepthStencilFormat;
        public int PresentationInterval;
        public int DisplayOrientation;
        public int RenderTargetUsage;
    }

    [DllImport("main", EntryPoint = "tml_pocket_bridge_get_display_size")]
    private static extern long BridgeGetDisplaySize();

    [DllImport("main", EntryPoint = "tml_pocket_bridge_get_thermal_pressure")]
    private static extern int BridgeGetThermalPressure();

    [DllImport("main", EntryPoint = "tml_pocket_bridge_recent_process_pss_kib")]
    private static extern int BridgeRecentProcessPssKiB();

    [DllImport("SDL2", EntryPoint = "SDL_SetMainReady", CallingConvention = CallingConvention.Cdecl)]
    private static extern void SdlSetMainReady();

    [DllImport("SDL2", EntryPoint = "SDL_Init", CallingConvention = CallingConvention.Cdecl)]
    private static extern int SdlInit(uint flags);

    [DllImport("SDL2", EntryPoint = "SDL_Quit", CallingConvention = CallingConvention.Cdecl)]
    private static extern void SdlQuit();

    [DllImport("SDL2", EntryPoint = "SDL_GetError", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr SdlGetError();

    [DllImport("SDL2", EntryPoint = "SDL_GetCurrentVideoDriver", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr SdlGetCurrentVideoDriver();

    [DllImport("SDL2", EntryPoint = "SDL_GetCurrentAudioDriver", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr SdlGetCurrentAudioDriver();

    [DllImport("SDL2", EntryPoint = "SDL_CreateWindow", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr SdlCreateWindow(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string title,
        int x,
        int y,
        int w,
        int h,
        uint flags);

    [DllImport("SDL2", EntryPoint = "SDL_DestroyWindow", CallingConvention = CallingConvention.Cdecl)]
    private static extern void SdlDestroyWindow(IntPtr window);

    [DllImport("FNA3D", EntryPoint = "FNA3D_LinkedVersion", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint Fna3dLinkedVersion();

    [DllImport("FNA3D", EntryPoint = "FNA3D_PrepareWindowAttributes", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint Fna3dPrepareWindowAttributes();

    [DllImport("FNA3D", EntryPoint = "FNA3D_CreateDevice", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr Fna3dCreateDevice(ref Fna3dPresentationParameters presentationParameters, byte debugMode);

    [DllImport("FNA3D", EntryPoint = "FNA3D_DestroyDevice", CallingConvention = CallingConvention.Cdecl)]
    private static extern void Fna3dDestroyDevice(IntPtr device);

    [DllImport("FAudio", EntryPoint = "FAudioLinkedVersion", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint FAudioLinkedVersion();
}
