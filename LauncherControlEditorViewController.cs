using Foundation;
using UIKit;

namespace RotatingArtLauncher;

internal sealed class LauncherControlEditorViewController(GameEntry game, Action updated) : UIViewController
{
    private UIView? editor;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.FromRGB(19, 27, 55);
        ModalInPresentation = true;
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        if (editor is not null) return;
        try
        {
            var profile = InputProfile.Load(game);
            var snapshot = GameControls.LauncherEditorSnapshot(View!, profile, game.UsesTerrariaDisplaySettings);
            bool Save(List<ControlPlacement> items)
            {
                try
                {
                    profile.Save(CustomControls.StorageKey(profile.Get("ControlStyle")), CustomControls.Write(items));
                    if (profile.Get("Touch", "On") == "Off") profile.Save("Touch", "On");
                    DismissViewController(true, () => { updated(); editor?.RemoveFromSuperview(); editor?.Dispose(); editor = null; });
                    return true;
                }
                catch (Exception error) { Report(error.Message); return false; }
            }
            bool SavePocket(List<List<ControlPlacement>> presets, int activePreset)
            {
                try
                {
                    var changes = new Dictionary<string, string>(StringComparer.Ordinal);
                    for (var index = 0; index < 4; index++)
                        changes[CustomControls.PocketPresetKey(index + 1)] = CustomControls.Write(presets[index]);
                    changes["PocketCustomPreset"] = activePreset.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    if (profile.Get("Touch", "On") == "Off") changes["Touch"] = "On";
                    profile.SaveMany(changes);
                    DismissViewController(true, () => { updated(); editor?.RemoveFromSuperview(); editor?.Dispose(); editor = null; });
                    return true;
                }
                catch (Exception error) { Report(error.Message); return false; }
            }
            void Cancel() => DismissViewController(true, () => { editor?.RemoveFromSuperview(); editor?.Dispose(); editor = null; });
            editor = CustomControls.IsPocket(profile.Get("ControlStyle"))
                ? PocketNativePanel.Editor(View!.Bounds, snapshot, this, profile, SavePocket, Cancel)
                : new ControlEditor(View!.Bounds, snapshot, () => this, text => Hotkey.Parse(text, SdlInput.Parse), Save);
            View.AddSubview(editor);
        }
        catch (Exception error) { Report(error.Message); }
    }

    private void Report(string message)
    {
        var alert = UIAlertController.Create("Controls", message, UIAlertControllerStyle.Alert);
        alert.AddAction(UIAlertAction.Create("OK", UIAlertActionStyle.Default, null));
        if (editor is null) alert.AddAction(UIAlertAction.Create("Close editor", UIAlertActionStyle.Cancel, _ => DismissViewController(true, null)));
        PresentViewController(alert, true, null);
    }
}
