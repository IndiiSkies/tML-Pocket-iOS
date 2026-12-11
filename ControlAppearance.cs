using CoreGraphics;
using UIKit;
using System.Runtime.InteropServices;

namespace RotatingArtLauncher;

internal static class ControlAppearance
{
    [DllImport("__Internal", EntryPoint = "ral_control_skin_apply")]
    private static extern void ApplyArtwork(IntPtr view, [MarshalAs(UnmanagedType.LPUTF8Str)] string id, [MarshalAs(UnmanagedType.LPUTF8Str)] string label);
    [DllImport("__Internal", EntryPoint = "ral_control_skin_state")]
    private static extern void State(IntPtr view, double x, double y, int pressed);
    [DllImport("__Internal", EntryPoint = "ral_potion_radial_select")]
    public static extern int PotionSelection(double x, double y, double radius);
    public static void UpdateState(UIView view, CGPoint direction, bool pressed, bool aimAndUse = true) => State(view.Handle, (double)direction.X, (double)direction.Y, (pressed ? 1 : 0) | (aimAndUse ? 2 : 0) | PocketGameBridge.StateFlags());

    public static CGSize Size(ControlPlacement item, CGSize fallback, CGSize viewport)
    {
        var unit = Math.Min((double)viewport.Width, (double)viewport.Height);
        return new CGSize(item.Width > 0 ? Math.Clamp(item.Width * unit, 32, 300) : (double)fallback.Width,
            item.Height > 0 ? Math.Clamp(item.Height * unit, 32, 300) : (double)fallback.Height);
    }

    public static void Apply(UIView view, ControlPlacement item)
    {
        if (item.UseArtwork)
        {
            view.BackgroundColor = UIColor.Clear; view.Layer.BorderWidth = 0; view.Layer.CornerRadius = 0;
            foreach (var label in view.Subviews.OfType<UILabel>().Concat(view is UILabel ownLabel ? [ownLabel] : Array.Empty<UILabel>())) label.TextColor = UIColor.Clear;
            ApplyArtwork(view.Handle, PocketControlActions.Artwork(item), item.Label);
            return;
        }
        view.ViewWithTag(0x504353)?.RemoveFromSuperview();
        view.BackgroundColor = Color(item.Background).ColorWithAlpha((nfloat)item.Opacity);
        view.Layer.CornerRadius = (nfloat)(item.Shape == "RECTANGLE" ? 8 : Math.Min((double)view.Bounds.Width, (double)view.Bounds.Height) / 2);
        view.Layer.BorderWidth = 1.5f;
        view.Layer.BorderColor = UIColor.FromRGB(170, 170, 170).ColorWithAlpha(.5f).CGColor;
        foreach (var label in view.Subviews.OfType<UILabel>().Concat(view is UILabel own ? [own] : Array.Empty<UILabel>()))
            label.TextColor = Color(item.Foreground);
    }

    private static UIColor Color(string hex) => uint.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var rgb)
        ? UIColor.FromRGB((int)((rgb >> 16) & 255), (int)((rgb >> 8) & 255), (int)(rgb & 255)) : UIColor.White;
}
