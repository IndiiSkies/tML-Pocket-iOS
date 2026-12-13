using Foundation;
using UIKit;
using WebKit;

namespace RotatingArtLauncher;

internal static class AppAnalytics
{
    private static WKWebView? measurement;
    private static readonly InformationNavigation navigation = new();
    internal static bool Enabled => NSUserDefaults.StandardUserDefaults.BoolForKey("Ather2DAnalytics");
    internal static void SetEnabled(bool enabled)
    {
        NSUserDefaults.StandardUserDefaults.SetBool(enabled, "Ather2DAnalytics");
        measurement?.StopLoading();
        measurement?.Dispose();
        measurement = null;
        if (enabled) Track("app_open");
    }
    internal static void Track(string name)
    {
        if (!Enabled || name is not ("app_open" or "game_launch")) return;
        measurement?.StopLoading();
        measurement?.Dispose();
        using var configuration = new WKWebViewConfiguration { WebsiteDataStore = WKWebsiteDataStore.NonPersistentDataStore };
        measurement = new WKWebView(CoreGraphics.CGRect.Empty, configuration);
        measurement.NavigationDelegate = navigation;
        measurement.LoadRequest(new NSUrlRequest(new NSUrl("https://ather2d.com/app-analytics#" + name)));
    }
}

internal sealed class InformationNavigation : WKNavigationDelegate
{
    public override void DecidePolicy(WKWebView webView, WKNavigationAction navigationAction, Action<WKNavigationActionPolicy> decisionHandler)
    {
        var url = navigationAction.Request.Url;
        decisionHandler(url?.Scheme == "https" && url.Host == "ather2d.com"
            ? WKNavigationActionPolicy.Allow : WKNavigationActionPolicy.Cancel);
    }
}

internal sealed class AboutViewController : UIViewController
{
    [System.Runtime.InteropServices.DllImport("__Internal", EntryPoint = "ral_launcher_licenses_create")]
    private static extern IntPtr Create();
    private UIViewController? host;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        Title = "About & licenses";
        host = ObjCRuntime.Runtime.GetNSObject<UIViewController>(Create(), owns: true)
            ?? throw new InvalidOperationException("Could not create native license screen.");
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
        host.DidMoveToParentViewController(this);
    }
}
