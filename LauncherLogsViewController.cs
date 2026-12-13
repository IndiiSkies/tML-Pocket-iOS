using Foundation;
using UIKit;

namespace RotatingArtLauncher;

internal sealed class LauncherLogsViewController(GameEntry? game=null) : UITableViewController(UITableViewStyle.InsetGrouped)
{
    private sealed record Entry(string Title,string Path,string Kind);
    private Entry[] files=[];
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();Title="Diagnostics";
        PocketDiagnostics.Initialize();
        Reload();
        NavigationItem.RightBarButtonItem=new UIBarButtonItem(UIBarButtonSystemItem.Refresh,(_,_)=>Reload());
    }
    private void Reload()
    {
        var reports=PocketDiagnostics.Journal.Reports().Select(path=>new Entry("Run report · "+PocketDiagnostics.SessionForReport(path),path,"Crash / run journal"));
        var logs=PocketDiagnostics.GameLogs(game).Select(path=>new Entry(System.IO.Path.GetFileName(path),path,"Game log"));
        var ios=PocketDiagnostics.SystemDiagnostics().Select(path=>new Entry("iOS MetricKit diagnostics",path,"System diagnostic payload"));
        var launcher=new[]{"launcher-exception.json","launcher-exception.log"}.Select(name=>Path.Combine(PocketDiagnostics.Root,name)).Where(File.Exists).Select(path=>new Entry("Unhandled process exception",path,"Process diagnostic journal"));
        files=reports.Concat(logs).Concat(ios).Concat(launcher).OrderByDescending(x=>File.GetLastWriteTimeUtc(x.Path)).ToArray();
        var preview=new UITextView{Editable=false,ScrollEnabled=true,Font=UIFont.FromName("Menlo-Regular",11),Text=PocketDiagnostics.RecentLogs(game),BackgroundColor=UIColor.Clear,TextColor=UIColor.Label};
        preview.Frame=new CoreGraphics.CGRect(16,0,Math.Max(200,View!.Bounds.Width-32),360);TableView.TableFooterView=preview;
        TableView.ReloadData();
    }
    private static readonly string[] Actions=["Refresh","Export game logs","Share latest crash diagnostic ZIP","Export launcher logs"];
    public override nint NumberOfSections(UITableView tableView)=>2;
    public override string? TitleForHeader(UITableView tableView,nint section)=>section==0?"View recent logs from this device":"Reports and log files";
    public override nint RowsInSection(UITableView tableView,nint section)=>section==0?Actions.Length:files.Length;
    public override UITableViewCell GetCell(UITableView tableView,NSIndexPath indexPath)
    {
        if(indexPath.Section==0){var action=new UITableViewCell(UITableViewCellStyle.Default,"action");action.AccessibilityTraits=UIAccessibilityTrait.Button;action.TextLabel!.Text=Actions[indexPath.Row];action.TextLabel.TextColor=UIColor.SystemBlue;return action;}
        var item=files[indexPath.Row];var cell=new UITableViewCell(UITableViewCellStyle.Subtitle,"diagnostic");
        using var content=cell.DefaultContentConfiguration;content.Text=item.Title;content.SecondaryText=item.Kind+" · "+File.GetLastWriteTime(item.Path).ToString("g");
        cell.ContentConfiguration=content;cell.Accessory=UITableViewCellAccessory.DisclosureIndicator;return cell;
    }
    public override void RowSelected(UITableView tableView,NSIndexPath indexPath)
    {
        tableView.DeselectRow(indexPath,true);
        if(indexPath.Section==0){
            switch(indexPath.Row){
                case 0:Reload();break;
                case 1:Export(()=>PocketDiagnostics.GameArchive(game));break;
                case 2:if(PocketDiagnostics.LatestCrash() is {} session)Export(()=>PocketDiagnostics.Archive(session,game));else DiagnosticReportViewController.Error(this,"No crash diagnostic report is available on this device.");break;
                case 3:Export(PocketDiagnostics.LauncherArchive);break;
            }return;
        }
        var item=files[indexPath.Row];
        NavigationController?.PushViewController(new DiagnosticReportViewController(item.Path,game,item.Kind=="Crash / run journal"?PocketDiagnostics.SessionForReport(item.Path):null),true);
    }
    private void Export(Func<string> create)
    {
        try {DiagnosticReportViewController.Share(this,create(),NavigationItem.RightBarButtonItem);}
        catch(Exception e){DiagnosticReportViewController.Error(this,e.Message);}
    }
}

internal sealed class DiagnosticReportViewController(string path,GameEntry? game=null,string? session=null,Action? onClose=null):UIViewController
{
    private string text="";
    private bool closed;
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();Title=session!=null?"Game run report":Path.GetFileName(path);
        text=PocketCrashJournal.Tail(path,3*PocketCrashJournal.LogLimit);
        if(string.IsNullOrEmpty(text))text="This diagnostic file is no longer available.";
        var view=new UITextView{Editable=false,Font=UIFont.FromName("Menlo-Regular",12)??UIFont.SystemFontOfSize(12),Text=text,AccessibilityIdentifier="diagnostics.report"};View=view;
        if(onClose!=null)NavigationItem.LeftBarButtonItem=new UIBarButtonItem("Close",UIBarButtonItemStyle.Done,(_,_)=>{Closed();DismissViewController(true,null);});
        NavigationItem.RightBarButtonItems=[
            new UIBarButtonItem(UIBarButtonSystemItem.Action,(_,_)=>{
                try{Share(this,session!=null?PocketDiagnostics.Archive(session,game):path,NavigationItem.RightBarButtonItems?.FirstOrDefault());}
                catch(Exception e){Error(this,e.Message);}
            }),
            new UIBarButtonItem("Copy report",UIBarButtonItemStyle.Plain,(_,_)=>UIPasteboard.General.String=text)
        ];
    }
    private void Closed(){if(closed)return;closed=true;onClose?.Invoke();}
    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        if(IsBeingDismissed || NavigationController?.IsBeingDismissed==true)Closed();
    }
    internal static void Share(UIViewController owner,string path,UIBarButtonItem? anchor)
    {
        using var url=NSUrl.FromFilename(path);var share=new UIActivityViewController([url],null);
        if(share.PopoverPresentationController is {} popover){if(anchor!=null)popover.BarButtonItem=anchor;else{popover.SourceView=owner.View;popover.SourceRect=owner.View!.Bounds;}}
        owner.PresentViewController(share,true,null);
    }
    internal static void Error(UIViewController owner,string message)
    {
        var alert=UIAlertController.Create("Diagnostics",message,UIAlertControllerStyle.Alert);alert.AddAction(UIAlertAction.Create("OK",UIAlertActionStyle.Default,null));owner.PresentViewController(alert,true,null);
    }
}
