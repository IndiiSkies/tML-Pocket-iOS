using CoreGraphics;
using Foundation;
using ObjCRuntime;
using System.Runtime.InteropServices;
using System.Text.Json;
using UIKit;

namespace RotatingArtLauncher;

// SwiftUI owns the Pocket UI. All actions return through this native allowlist.
internal sealed class PocketNativePanel : UIView
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int PanelCallback(IntPtr command, IntPtr context);
    private static readonly PanelCallback Callback = Receive;
    [DllImport("__Internal", EntryPoint = "ral_pocket_panel_create")]
    private static extern IntPtr Create([MarshalAs(UnmanagedType.LPUTF8Str)] string? json, PanelCallback callback, IntPtr context);
    [DllImport("__Internal", EntryPoint = "ral_pocket_panel_disconnect")]
    private static extern void Disconnect(IntPtr controller);
    private readonly Func<string, bool> action;
    private UIViewController? host;
    private readonly bool passThrough;
    private GCHandle context;

    private PocketNativePanel(CGRect frame, UIViewController? parent, string? json, Func<string, bool> action, bool passThrough = false) : base(frame)
    {
        this.action = action;this.passThrough=passThrough;
        context = GCHandle.Alloc(this, GCHandleType.Weak);
        host = Runtime.GetNSObject<UIViewController>(Create(json, Callback, GCHandle.ToIntPtr(context)), owns: true)
            ?? throw new InvalidOperationException("Could not create native Pocket UI.");
        AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
        parent?.AddChildViewController(host);
        host.View!.Frame = Bounds; host.View.AutoresizingMask = AutoresizingMask;
        AddSubview(host.View); host.DidMoveToParentViewController(parent);
    }

    public override bool PointInside(CGPoint point,UIEvent? uievent)=>passThrough&&host?.View is { } content?content.PointInside(content.ConvertPointFromView(point,this),uievent):base.PointInside(point,uievent);

    internal static UIView Editor(CGRect frame, IEnumerable<EditorControl> snapshot, UIViewController? parent,
        InputProfile profile, Func<List<List<ControlPlacement>>, int, bool> save, Action cancel)
    {
        var unit = Math.Max(1, Math.Min((double)frame.Width, (double)frame.Height));
        var controls = snapshot.Select(item => item.Placement with
        {
            Width = item.Placement.Width > 0 ? item.Placement.Width : (double)item.Size.Width / unit,
            Height = item.Placement.Height > 0 ? item.Placement.Height : (double)item.Size.Height / unit
        }).ToList();
        var active = CustomControls.ActivePocketPreset(profile);
        var presets = Enumerable.Range(1, 4).Select(index => CustomControls.PocketPreset(profile, index, index == 1 ? controls : null)).ToList();
        var payload = new PocketEditorPayload(presets[active - 1], CustomControls.PocketDefaults(simple: true),
            CustomControls.PocketDefaults(), PocketControlActions.All, presets, active);
        var json = JsonSerializer.Serialize(payload, CustomControlsJsonContext.Default.PocketEditorPayload);
        return new PocketNativePanel(frame, parent, json, command =>
        {
            if (command == "cancel") { cancel(); return true; }
            if (!command.StartsWith("save|", StringComparison.Ordinal)) return false;
            PocketEditorDocument? document;
            try { document = JsonSerializer.Deserialize(command[5..], CustomControlsJsonContext.Default.PocketEditorDocument); }
            catch (JsonException) { return false; }
            if (document?.Presets is not { Count: 4 } || document.ActivePreset is < 1 or > 4) return false;
            try
            {
                foreach (var items in document.Presets)
                {
                    if (items is null || items.Count is 0 or > 256) return false;
                    var ids = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var item in items)
                    {
                        if (item is null || string.IsNullOrWhiteSpace(item.Id) || item.Id.Length > 128
                            || !ids.Add(item.Id) || item.Label is null || item.Label.Length > 128
                            || item.Action is null || item.Binding is null || item.Binding.Length > 128
                            || !double.IsFinite(item.X) || !double.IsFinite(item.Y)
                            || !double.IsFinite(item.Width) || !double.IsFinite(item.Height)
                            || !double.IsFinite(item.Opacity)) return false;
                        if (item.Action.Length > 0 && !PocketControlActions.All.Any(x => x.Id == item.Action && x.Supported)) return false;
                        if (item.Binding.Length > 0) Hotkey.Parse(item.Binding, SdlInput.Parse);
                    }
                }
            }
            catch (FormatException) { return false; }
            return save(document.Presets, document.ActivePreset);
        });
    }

    internal static UIView Pause(CGRect frame, UIViewController? parent, Func<string, bool> action, string initialPage = "pause", string kind = "gameplay")
    {
        var root = PocketGameBridge.NativeUiRoot ?? throw new IOException("PocketUIBridge is unavailable.");
        var assets = Path.Combine(NSBundle.MainBundle.BundlePath, "Assets");
        var payload = new Dictionary<string, string> {
            ["kind"] = kind, ["initialPage"] = initialPage, ["bridgeRoot"] = root,
            ["fontRoot"] = Path.Combine(assets, "PocketGameFonts"),
            ["artworkRoot"] = Path.Combine(assets, "PocketDrawings"),
            ["stringsRoot"] = Path.Combine(assets, "PocketGameplayStrings")
        };
        return new PocketNativePanel(frame, parent, JsonSerializer.Serialize(payload, CustomControlsJsonContext.Default.DictionaryStringString), action, passThrough:kind=="live-controls");
    }
    private static int Receive(IntPtr command, IntPtr handle)
    {
        try
        {
            return GCHandle.FromIntPtr(handle).Target is PocketNativePanel panel && panel.action(Marshal.PtrToStringUTF8(command) ?? "") ? 1 : 0;
        }
        catch (Exception error) { Console.Error.WriteLine("Pocket native UI: " + error.Message); return 0; }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && host is { } controller)
        {
            Disconnect(controller.Handle); controller.WillMoveToParentViewController(null);
            controller.View?.RemoveFromSuperview(); controller.RemoveFromParentViewController(); controller.Dispose(); host = null;
            if (context.IsAllocated) context.Free();
        }
        base.Dispose(disposing);
    }
}
