using Foundation;
using UIKit;

namespace RotatingArtLauncher;

internal sealed class LauncherLogsViewController(GameEntry game) : UITableViewController(UITableViewStyle.InsetGrouped)
{
    private string[] files = [];
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        Title = "Diagnostics";
        var roots = new[] { Path.Combine(TModLoaderCompatibility.SaveDirectory(game.AssemblyPath), "Logs"),
            Path.Combine(Path.GetDirectoryName(game.AssemblyPath)!, "Logs") };
        files = roots.Where(Directory.Exists).SelectMany(root => Directory.EnumerateFiles(root, "*.log"))
            .Distinct(StringComparer.Ordinal).OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
        if (files.Length == 0) TableView.BackgroundView = new UILabel
        {
            Text = "No game logs yet.\nLogs appear here after the game writes them.", Lines = 0,
            TextAlignment = UITextAlignment.Center, TextColor = UIColor.SecondaryLabel
        };
    }

    public override nint RowsInSection(UITableView tableView, nint section) => files.Length;
    public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
    {
        var cell = new UITableViewCell(UITableViewCellStyle.Subtitle, "log");
        using var content = cell.DefaultContentConfiguration;
        content.Text = Path.GetFileName(files[indexPath.Row]);
        content.SecondaryText = File.GetLastWriteTime(files[indexPath.Row]).ToString("g");
        cell.ContentConfiguration = content; cell.Accessory = UITableViewCellAccessory.DisclosureIndicator;
        return cell;
    }

    public override void RowSelected(UITableView tableView, NSIndexPath indexPath)
    {
        tableView.DeselectRow(indexPath, true);
        NavigationController?.PushViewController(new LogViewController(files[indexPath.Row]), true);
    }

    private sealed class LogViewController(string path) : UIViewController
    {
        public override void ViewDidLoad()
        {
            base.ViewDidLoad(); Title = Path.GetFileName(path);
            var text = new UITextView { Editable = false, Font = UIFont.FromName("Menlo-Regular", 12) ?? UIFont.SystemFontOfSize(12) };
            try
            {
                using var stream = File.OpenRead(path);
                if (stream.Length > 512 * 1024) stream.Seek(-512 * 1024, SeekOrigin.End);
                using var reader = new StreamReader(stream);
                text.Text = reader.ReadToEnd();
            }
            catch (Exception error) { text.Text = error.Message; }
            View = text;
            NavigationItem.RightBarButtonItem = new UIBarButtonItem(UIBarButtonSystemItem.Action, (_, _) =>
            {
                using var url = NSUrl.FromFilename(path);
                var share = new UIActivityViewController([url], null);
                if (share.PopoverPresentationController is { } popover) popover.BarButtonItem = NavigationItem.RightBarButtonItem;
                PresentViewController(share, true, null);
            });
        }
    }
}
