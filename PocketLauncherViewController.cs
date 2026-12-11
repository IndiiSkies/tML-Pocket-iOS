using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Foundation;
using UIKit;
using UniformTypeIdentifiers;

namespace RotatingArtLauncher;

// Swift owns presentation; only this allowlisted adapter can invoke our existing
// launcher APIs. Reference Pocket services are never loaded or called.
internal sealed partial class PocketLauncherViewController : UIViewController
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ActionCallback(IntPtr json, IntPtr context);
    private static readonly ActionCallback Callback = ReceiveAction;
    [DllImport("__Internal", EntryPoint = "ral_launcher_create")]
    private static extern IntPtr Create(ActionCallback callback, IntPtr context);
    [DllImport("__Internal", EntryPoint = "ral_launcher_update")]
    private static extern void Update(IntPtr controller, [MarshalAs(UnmanagedType.LPUTF8Str)] string json);
    [DllImport("__Internal", EntryPoint = "ral_launcher_disconnect")]
    private static extern void Disconnect(IntPtr controller);

    private GCHandle callbackHandle;
    private UIViewController? host;
    private UIDocumentPickerViewController? picker;
    private NSTimer? timer;
    private IReadOnlyList<GameEntry> games = [];
    private GameEntry? selected;
    private bool busy;
    private bool launching;
    private string message = "";
    private string? lastSnapshot;
#if RAL_CORECLR_EXPERIMENT
    private bool jitTestLaunched;
#endif
    private static string GameId(GameEntry game) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(game.AssemblyPath)))[..16];
    private static string LauncherName => NSBundle.MainBundle.ObjectForInfoDictionary("CFBundleDisplayName")?.ToString() ?? "tModLoader Preview";
    private static bool IsBundledPreview(GameEntry game) => TModLoaderCompatibility.IsLegacy(game.AssemblyPath) &&
        Path.GetFileName(Path.GetDirectoryName(game.AssemblyPath)) == "tModLoader-1.3" &&
        File.Exists(Path.Combine(NSBundle.MainBundle.BundlePath, "BundledGames", "tModLoader-1.3", TModLoaderCompatibility.LegacyExecutable));
    private static string ProfileTitle(GameEntry game) => IsBundledPreview(game) ? "tModLoader preview" : game.Title;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        callbackHandle = GCHandle.Alloc(this, GCHandleType.Weak);
        host = ObjCRuntime.Runtime.GetNSObject<UIViewController>(Create(Callback, GCHandle.ToIntPtr(callbackHandle)), owns: true)
            ?? throw new InvalidOperationException("Could not create the SwiftUI launcher.");
        AddChildViewController(host);
        var content = host.View!;
        content.TranslatesAutoresizingMaskIntoConstraints = false;
        View!.AddSubview(content);
        NSLayoutConstraint.ActivateConstraints([
            content.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor),
            content.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),
            content.TopAnchor.ConstraintEqualTo(View.TopAnchor),
            content.BottomAnchor.ConstraintEqualTo(View.BottomAnchor)
        ]);
        View.BackgroundColor = UIColor.FromRGB(19, 27, 55);
        host.DidMoveToParentViewController(this);
        Reload();
        AppAnalytics.Track("app_open");
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        NavigationController?.SetNavigationBarHidden(true, animated);
        Reload();
        timer?.Invalidate();
        timer = NSTimer.CreateRepeatingScheduledTimer(TimeSpan.FromSeconds(3), _ => Publish());
    }

    public override void ViewWillDisappear(bool animated)
    {
        timer?.Invalidate();
        timer = null;
        base.ViewWillDisappear(animated);
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        if (GameLibrary.HasBundledGamesToInstall()) RefreshLibrary();
#if RAL_CORECLR_EXPERIMENT
        else if (!jitTestLaunched && CoreClrRuntime.GameTestRequested)
        {
            jitTestLaunched = true;
            var legacy = games.FirstOrDefault(game => TModLoaderCompatibility.IsLegacy(game.AssemblyPath));
            if (legacy is not null) { selected = legacy; BeginLaunch(legacy); }
            else CoreClrRuntime.Trace("No prepared Legacy game was found for the JIT launch test.");
        }
#endif
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            workshopQuery?.Cancel();workshopDownload?.Cancel();
            timer?.Invalidate();
            timer = null;
            if (host is not null) Disconnect(host.Handle);
            if (callbackHandle.IsAllocated) callbackHandle.Free();
        }
        base.Dispose(disposing);
    }

    [ObjCRuntime.MonoPInvokeCallback(typeof(ActionCallback))]
    private static void ReceiveAction(IntPtr json, IntPtr context)
    {
        // Exceptions must never cross the Swift/C ABI boundary.
        PocketLauncherViewController? owner = null;
        try
        {
            owner = GCHandle.FromIntPtr(context).Target as PocketLauncherViewController;
            if (owner is null || owner.busy) return;
            using var document = JsonDocument.Parse(Marshal.PtrToStringUTF8(json) ?? "{}");
            var root = document.RootElement;
            owner.HandleAction(root.GetProperty("type").GetString() ?? "",
                root.GetProperty("id").GetString() ?? "", root.GetProperty("value").GetString() ?? "");
        }
        catch (Exception error) { owner?.ShowMessage("Couldn’t complete action", error.GetBaseException().Message); }
    }

    private void HandleAction(string type, string id, string value)
    {
        switch (type)
        {
            case "refresh": RefreshLibrary(); break;
            case "importFolder": PickFolder(); break;
            case "workshopQuery": QueryWorkshop(value); break;
            case "workshopDetails": QueryWorkshop("{}",id); break;
            case "workshopDownload": DownloadWorkshop(id,value=="dependencies"); break;
            case "workshopCancel": workshopQuery?.Cancel(); workshopDownload?.Cancel(); break;
            case "select":
                if(workshopDownload!=null)throw new IOException("Cancel or finish the Workshop download before switching games.");
                ResetWorkshop();
                selected = games.FirstOrDefault(game => GameId(game) == id) ?? throw new IOException("That game is no longer in the library.");
                NSUserDefaults.StandardUserDefaults.SetString(selected.AssemblyPath, "PocketLauncher.selectedGame");
                Publish();
                break;
            case "launch" when selected is not null: BeginLaunch(selected); break;
            case "importMods" when selected is not null && TModLoaderCompatibility.IsPrepared(selected.AssemblyPath): PickMods(selected); break;
            case "runtime" when selected is not null && TModLoaderCompatibility.IsLegacy(selected.AssemblyPath):
                if (value is not ("JITless" or "JIT")) throw new IOException("Unsupported runtime.");
                InputProfile.Load(selected).Save("Runtime", value);
                Publish();
                break;
            case "editControls" when selected is not null:
                var editor = new LauncherControlEditorViewController(selected, Reload) { ModalPresentationStyle = UIModalPresentationStyle.FullScreen };
                PresentViewController(editor, true, null);
                break;
            case "logs" when selected is not null:
                NavigationController?.SetNavigationBarHidden(false, true);
                NavigationController?.PushViewController(new LauncherLogsViewController(selected), true);
                break;
            case "setting" when selected is not null: SaveSetting(id, value); break;
            case "about":
                NavigationController?.SetNavigationBarHidden(false, true);
                NavigationController?.PushViewController(new AboutViewController(), true);
                break;
            default: throw new IOException("[not implemented]");
        }
    }

    private static bool JitAvailable
    {
        get
        {
#if RAL_CORECLR_EXPERIMENT
            return true;
#else
            return false;
#endif
        }
    }

    private static string RuntimeNote
    {
        get
        {
#if RAL_CORECLR_EXPERIMENT
            return "JIT is included. Connect the Mac JIT helper before launching with JIT. Selecting JIT does not activate it. Restart Preview before switching runtimes after playing.";
#elif RAL_SIMULATOR
            return "JIT requires the physical-device build and Mac JIT helper. Your choice is saved; use JITless to play in the simulator.";
#else
            return "This package does not include the JIT backend. Install the dual-runtime Preview build to play with JIT. Your runtime choice is saved.";
#endif
        }
    }

    private PocketMod[] ReadMods()
    {
        if (selected is null || !TModLoaderCompatibility.IsPrepared(selected.AssemblyPath)) return [];
        var path = Path.Combine(TModLoaderCompatibility.SaveDirectory(selected.AssemblyPath), "Mods");
        if (!Directory.Exists(path)) return [];
        return Directory.EnumerateFiles(path).Where(file => Path.GetExtension(file).Equals(".tmod", StringComparison.OrdinalIgnoreCase))
            .Select(file => new FileInfo(file)).OrderBy(file => file.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(file => new PocketMod(file.Name, Path.GetFileNameWithoutExtension(file.Name), file.Length)).ToArray();
    }

    private IEnumerable<PocketSetting> ReadSettings(GameEntry game)
    {
        var profile = InputProfile.Load(game);
        PocketSetting Mode(string id, string title, string group, string fallback, params string[] options) =>
            new(id, title, group, profile.Get(id, fallback), options);
        yield return Mode("ControlStyle", "Control system", "input", "Original controls", "Original controls", "Pocket controls");
        yield return Mode("Touch", "On-screen controls", "input", "On", "On", "Off");
        yield return Mode("Pointer", "Touch pointer", "input", game.UsesTerrariaDisplaySettings ? "Aim only" : "Tap and drag", "Tap and drag", "Aim only", "Trackpad");
        yield return Mode("Stick", "Controller right stick", "input", "In-game binding", "In-game binding", "Mouse aim");
        if (game.UsesTerrariaDisplaySettings)
        {
            yield return Mode("RenderScale", "Render scale", "rendering", "Automatic", "Automatic", "50%", "75%", "Native", "Custom…");
            yield return Mode("Renderer", "Graphics backend", "rendering", "Automatic", "Automatic", "OpenGL ES");
        }
        if (TModLoaderCompatibility.IsLauncherGame(game.AssemblyPath))
        {
            yield return Mode("Performance", "tModLoader performance mode", "runtime", "On", "On", "Off");
            yield return Mode("TextureMemory", "Texture memory", "rendering", "Automatic", "Automatic", "Compress", "Full precision");
            yield return Mode("HDR", "HDR lighting", "rendering", "Automatic", "Automatic", "Off");
        }
        foreach (var (id, label, fallback) in InputProfile.TouchBindings)
            yield return Mode(id, label, "touch", fallback);
        foreach (var button in InputProfile.ControllerButtons)
            yield return Mode($"Controller {button}", button, "controller", "");
    }

    private void SaveSetting(string id, string value)
    {
        var setting = ReadSettings(selected!).FirstOrDefault(item => item.Id == id)
            ?? throw new IOException("Unknown setting.");
        if (setting.Options.Length > 0)
        {
            if (id == "RenderScale" && !setting.Options.Contains(value))
            {
                if (!RenderScaleSettings.TryParseInput(value, out var scale)) throw new IOException("Enter a scale from 0.5 to 3.");
                value = RenderScaleSettings.Store(scale);
            }
            else if (!setting.Options.Contains(value) || value == "Custom…") throw new IOException("Unsupported setting value.");
        }
        else
        {
            value = value.Trim();
            if (value.Length > 0 && SdlInput.Parse(value) == 0) throw new IOException("Enter an SDL key name such as Space or Mouse Left.");
        }
        InputProfile.Load(selected!).Save(id, value);
        Publish();
    }

    private void Reload()
    {
        try
        {
            var previous = NSUserDefaults.StandardUserDefaults.StringForKey("PocketLauncher.selectedGame");
            games = GameLibrary.Read();
            selected = games.FirstOrDefault(game => game.AssemblyPath == previous) ??
                games.FirstOrDefault(IsBundledPreview) ?? games.FirstOrDefault(game => game.AssemblyPath == selected?.AssemblyPath) ?? games.FirstOrDefault();
            Publish();
        }
        catch (Exception error) { ShowMessage("Couldn’t open library", error.Message); }
    }

    private void Publish()
    {
        if (host is null) return;
        try
        {
            var enabled = false;
#if RAL_CORECLR_EXPERIMENT
            enabled = UIApplication.SharedApplication.ApplicationState == UIApplicationState.Active && CoreClrRuntime.IsJitEnabled;
#endif
            var snapshot = JsonSerializer.Serialize(new PocketSnapshot
            {
                Games = games.Select(game => new PocketGame(GameId(game), ProfileTitle(game), Path.GetFileName(Path.GetDirectoryName(game.AssemblyPath)) ?? "",
                    TModLoaderCompatibility.IsPrepared(game.AssemblyPath), TModLoaderCompatibility.IsLegacy(game.AssemblyPath), game.UsesTerrariaDisplaySettings)).ToArray(),
                SelectedID = selected is null ? "" : GameId(selected),
                BundledPreviewID = games.FirstOrDefault(IsBundledPreview) is { } preview ? GameId(preview) : "",
                Settings = selected is null ? [] : ReadSettings(selected).ToArray(), Busy = busy, Launching = launching, Message = message,
                JitAvailable = JitAvailable, JitEnabled = enabled,
                Runtime = selected is not null ? InputProfile.Load(selected).Get("Runtime", "JITless") : "JITless",
                RuntimeModes = selected is not null && TModLoaderCompatibility.IsLegacy(selected.AssemblyPath) ? ["JITless", "JIT"] : ["JITless"],
                RuntimeNote = RuntimeNote, Mods = ReadMods(), Workshop = workshop.ToJsonString(), WorkshopLoader = WorkshopLoader,
                Name = LauncherName,
                Version = $"{NSBundle.MainBundle.ObjectForInfoDictionary("CFBundleShortVersionString")} / build {NSBundle.MainBundle.ObjectForInfoDictionary("CFBundleVersion")}",
                DataLocation = selected is not null && TModLoaderCompatibility.IsPrepared(selected.AssemblyPath)
                    ? TModLoaderCompatibility.SaveDirectory(selected.AssemblyPath) : GameLibrary.Root
            }, PocketJsonContext.Default.PocketSnapshot);
            if (snapshot == lastSnapshot) return;
            Update(host.Handle, snapshot);
            lastSnapshot = snapshot;
        }
        catch (Exception error) { Console.Error.WriteLine($"Launcher state: {error}"); }
    }

    private void SetBusy(bool value, string text = "", bool isLaunching = false) { busy = value; launching = value && isLaunching; message = text; Publish(); }

    private async void RefreshLibrary()
    {
        if (busy) return;
        SetBusy(true, "Preparing games…");
        try { await Task.Run(GameLibrary.InstallBundledGames); }
        catch (Exception error) { ShowMessage("Couldn’t prepare games", error.Message); }
        finally { SetBusy(false); Reload(); }
    }

    private void BeginLaunch(GameEntry game)
    {
        if(workshopDownload!=null){ShowMessage("Download in progress","Finish or cancel the Workshop download before launching.");return;}
        workshopQuery?.Cancel();
        if (InputProfile.Load(game).Get("Runtime", "JITless") == "JIT" && !JitAvailable)
        {
            ShowMessage("JIT selection saved", RuntimeNote);
            return;
        }
        SetBusy(true, "Launching " + ProfileTitle(game) + "…", isLaunching: true);
        if (game.UsesTerrariaDisplaySettings)
            View?.Window?.WindowScene?.RequestGeometryUpdate(new UIWindowSceneGeometryPreferencesIOS(UIInterfaceOrientationMask.Landscape),
                error => Console.Error.WriteLine(error.LocalizedDescription));
        NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(400), _ =>
        {
            var window = View?.Window;
            try
            {
                AppAnalytics.Track("game_launch");
                var result = GameRuntime.Run(game, InputProfile.Load(game));
                if (result != 0) ShowMessage(game.Title, $"The game exited with code {result}.");
            }
            catch (Exception error)
            {
#if RAL_CORECLR_EXPERIMENT
                if (CoreClrRuntime.GameTestRequested) CoreClrRuntime.Trace(error.ToString());
#endif
                Console.Error.WriteLine(error);
                ShowMessage(game.Title + " stopped", error.GetBaseException().Message);
            }
            finally { window?.MakeKeyAndVisible(); SetBusy(false); }
        });
    }

    private void PickFolder()
    {
        if (picker is not null || PresentedViewController is not null) return;
        picker = new UIDocumentPickerViewController([UTTypes.Folder], asCopy: false);
        picker.WasCancelled += (_, _) => picker = null;
        picker.DidPickDocumentAtUrls += async (_, selection) =>
        {
            picker = null;
            if (selection.Urls.FirstOrDefault() is not { } url) return;
            SetBusy(true, "Importing game folder…");
            try { await Task.Run(() => GameLibrary.Import(url)); }
            catch (Exception error) { ShowMessage("Couldn’t import folder", error.Message); }
            finally { SetBusy(false); Reload(); }
        };
        PresentViewController(picker, true, null);
    }

    private void PickMods(GameEntry game)
    {
        if (picker is not null || PresentedViewController is not null) return;
        picker = new UIDocumentPickerViewController([UTType.CreateFromIdentifier("org.tmodloader.tmod") ?? UTTypes.Data], asCopy: false) { AllowsMultipleSelection = true };
        picker.WasCancelled += (_, _) => picker = null;
        picker.DidPickDocumentAtUrls += async (_, selection) =>
        {
            picker = null;
            var urls = selection.Urls;
            if (urls.Length == 0) return;
            SetBusy(true, "Importing mods…");
            try
            {
                var failures = await Task.Run(() =>
                {
                    var errors = new List<string>();
                    foreach (var url in urls)
                        try { GameLibrary.ImportMod(url, game.AssemblyPath); }
                        catch (Exception error) { errors.Add($"{url.LastPathComponent}: {error.Message}"); }
                    return errors;
                });
                ShowMessage($"Imported {urls.Length - failures.Count} of {urls.Length} mods",
                    "Enable imported mods in the game's Mods menu.\n" + string.Join("\n", failures));
            }
            catch (Exception error) { ShowMessage("Couldn’t import mods", error.Message); }
            finally { SetBusy(false); Publish(); }
        };
        PresentViewController(picker, true, null);
    }

    private void ShowMessage(string title, string text)
    {
        // Let document pickers and SwiftUI state updates finish before presenting.
        NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(400), _ =>
        {
            var alert = UIAlertController.Create(title, text, UIAlertControllerStyle.Alert);
            alert.AddAction(UIAlertAction.Create("OK", UIAlertActionStyle.Default, null));
            var presenter = (UIViewController)this;
            while (presenter.PresentedViewController is { } presented) presenter = presented;
            presenter.PresentViewController(alert, true, null);
        });
    }
}
