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
    private GCHandle context;

    private PocketNativePanel(CGRect frame, UIViewController? parent, string? json, Func<string, bool> action) : base(frame)
    {
        this.action = action;
        context = GCHandle.Alloc(this, GCHandleType.Weak);
        host = Runtime.GetNSObject<UIViewController>(Create(json, Callback, GCHandle.ToIntPtr(context)), owns: true)
            ?? throw new InvalidOperationException("Could not create native Pocket UI.");
        AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
        parent?.AddChildViewController(host);
        host.View!.Frame = Bounds; host.View.AutoresizingMask = AutoresizingMask;
        AddSubview(host.View); host.DidMoveToParentViewController(parent);
    }

    internal static UIView Editor(CGRect frame, IEnumerable<EditorControl> snapshot, UIViewController? parent,
        Func<List<ControlPlacement>, bool> save, Action cancel)
    {
        var unit = Math.Max(1, Math.Min((double)frame.Width, (double)frame.Height));
        var controls = snapshot.Select(item => item.Placement with
        {
            Width = item.Placement.Width > 0 ? item.Placement.Width : (double)item.Size.Width / unit,
            Height = item.Placement.Height > 0 ? item.Placement.Height : (double)item.Size.Height / unit
        }).ToList();
        var payload = new PocketEditorPayload(controls, CustomControls.PocketDefaults(simple: true), CustomControls.PocketDefaults(), PocketControlActions.All);
        var json = JsonSerializer.Serialize(payload, CustomControlsJsonContext.Default.PocketEditorPayload);
        return new PocketNativePanel(frame, parent, json, command =>
        {
            if (command == "cancel") { cancel(); return true; }
            if (!command.StartsWith("save|", StringComparison.Ordinal)) return false;
            var items = CustomControls.Read(command[5..]);
            if (items.Count == 0) return false;
            foreach (var item in items)
            {
                if (item.Action.Length > 0 && !PocketControlActions.All.Any(x => x.Id == item.Action && x.Supported)) return false;
                if (item.Binding.Length > 0) Hotkey.Parse(item.Binding, SdlInput.Parse);
            }
            return save(items);
        });
    }

    internal static UIView Pause(CGRect frame, UIViewController? parent, Func<string, bool> action) => new PocketNativePanel(frame, parent, null, action);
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
