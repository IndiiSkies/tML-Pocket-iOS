using CoreGraphics;
using Foundation;
using UIKit;
using System.Globalization;

namespace RotatingArtLauncher;

// Native counterpart of Pocket's controls-properties / ButtonSurface fields.
internal sealed class PocketControlPropertiesViewController(ControlPlacement item, CGSize currentSize, CGSize viewport, Action saved) : UIViewController
{
    private UIScrollView scroll = null!;
    private readonly List<(UIView View, nfloat Height)> rows = [];

    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();
        scroll.Frame = View!.Bounds;
        nfloat y = View.SafeAreaInsets.Top + 20;
        foreach (var row in rows)
        {
            row.View.Frame = new CGRect(20, y, Math.Max(1, (double)View.Bounds.Width - 40), row.Height);
            y += row.Height + 12;
        }
        scroll.ContentSize = new CGSize(View.Bounds.Width, y + View.SafeAreaInsets.Bottom + 20);
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        Title = "Control appearance";
        View!.BackgroundColor = UIColor.SystemBackground;
        scroll = new UIScrollView { ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Never };
        View.AddSubview(scroll);
        void Add(UIView view, nfloat height) { rows.Add((view, height)); scroll.AddSubview(view); }
        void Label(string text) => Add(new UILabel { Text = text, Lines = 0, TextColor = UIColor.Label,
            Font = UIFont.SystemFontOfSize(15) }, 40);
        UITextField Field(string title, string text)
        {
            Label(title);
            var field = new UITextField { Text = text, BorderStyle = UITextBorderStyle.RoundedRect, AccessibilityLabel = title,
                TextColor = UIColor.Label, BackgroundColor = UIColor.SecondarySystemBackground,
                AutocorrectionType = UITextAutocorrectionType.No, AutocapitalizationType = UITextAutocapitalizationType.None };
            Add(field, 40); return field;
        }
        Label(item.Label + " · Pocket controls");
        Label("Size is a percentage of the screen's shorter side and adapts to rotation.");
        var unit = Math.Max(1, Math.Min((double)viewport.Width, (double)viewport.Height));
        var width = Field("Width (%)", ((item.Width > 0 ? item.Width : (double)currentSize.Width / unit) * 100).ToString("0.#", CultureInfo.InvariantCulture));
        var height = Field("Height (%)", ((item.Height > 0 ? item.Height : (double)currentSize.Height / unit) * 100).ToString("0.#", CultureInfo.InvariantCulture));
        width.KeyboardType = height.KeyboardType = UIKeyboardType.DecimalPad;
        Label("Decoration");
        var decoration = new UISegmentedControl(["Pocket skin", "Custom colors"]) { SelectedSegment = item.UseArtwork ? 0 : 1, AccessibilityLabel = "Control decoration" };
        Add(decoration, 36);
        Label("Shape and colors below apply to Custom colors.");
        Label("Shape");
        var shape = new UISegmentedControl(["Circle", "Rectangle"]) { SelectedSegment = item.Shape == "RECTANGLE" ? 1 : 0, AccessibilityLabel = "Control shape" };
        Add(shape, 36);
        Label("Background opacity");
        var opacity = new UISlider { MinValue = .05f, MaxValue = 1, Value = (float)item.Opacity, AccessibilityLabel = "Background opacity" };
        Add(opacity, 36);
        var background = Field("Background color (hex RGB)", item.Background);
        var foreground = Field("Text color (hex RGB)", item.Foreground);
        var error = new UILabel { TextColor = UIColor.SystemRed, Lines = 0 }; Add(error, 60);
        NavigationItem.LeftBarButtonItem = new UIBarButtonItem(UIBarButtonSystemItem.Cancel, (_, _) => DismissViewController(true, null));
        NavigationItem.RightBarButtonItem = new UIBarButtonItem(UIBarButtonSystemItem.Done, (_, _) =>
        {
            if (!double.TryParse(width.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var w) || !double.IsFinite(w) || w < 4 || w > 60 ||
                !double.TryParse(height.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var h) || !double.IsFinite(h) || h < 4 || h > 60)
            { error.Text = "Enter width and height from 4 to 60 percent."; return; }
            var bg = background.Text?.Trim().TrimStart('#') ?? "";
            var fg = foreground.Text?.Trim().TrimStart('#') ?? "";
            if (bg.Length != 6 || fg.Length != 6 || !bg.All(Uri.IsHexDigit) || !fg.All(Uri.IsHexDigit))
            { error.Text = "Colors need six hex digits, for example 2A2A2A."; return; }
            item.Width = w / 100; item.Height = h / 100; item.Shape = shape.SelectedSegment == 1 ? "RECTANGLE" : "CIRCLE";
            item.UseArtwork = decoration.SelectedSegment == 0;
            item.Opacity = opacity.Value; item.Background = bg; item.Foreground = fg;
            DismissViewController(true, saved);
        });
    }
}
