using CoreGraphics;
using Foundation;
using GameController;
using ObjCRuntime;
using UIKit;

namespace RotatingArtLauncher;

internal sealed class GameControls : IDisposable
{
    private readonly NSTimer timer;
    private readonly NSObject backgroundObserver;
    private readonly InputProfile profile;
    private readonly Dictionary<string, int> bindings = new(StringComparer.Ordinal);
    private readonly Dictionary<int, uint> sent = [];
    private readonly HashSet<int> immediateRelease = [];
    private readonly HashSet<int> heldImmediately = [];
    private readonly HashSet<int> wanted = [];
    private readonly List<int> released = [];
    private readonly int[] controllerBindings;
    private readonly bool controllerAim;
    private TouchSurface? surface;
    private uint desktopInputSerial;
    private UIView? gameView;
    private bool homeGestureDeferred;
    private string? previousHomeIndicatorHint;
    private UIButton? keyboardButton;
    private readonly List<UIButton> utilityButtons = [];
    private readonly HashSet<int> queuedPulses = [];
    private UIView? controlEditor;
    private UIView? pausePanel;
    private UIView? selectionPanel;
    private UIView? sourceControlPanel;
    private string? failedSelection;
    private UIView? pauseSnapshot;
    private long pauseOpenedAt;
    private bool pauseEnteredOptions;
    private string? requestedUtility;
    private NSLayoutConstraint? keyboardLeading;
    private bool keyboardOpenedManually;
    private bool keyboardDismissed;
    private const int KeyboardButtonHeight = 44;
    private bool textInputActive;
    private long lastTextInputRequest;

    public Action? UpdateDisplay { get; set; }
    public Func<TouchScene>? ReadTouchScene { get; set; }
    public Func<bool>? ReadTextInput { get; set; }
    public Func<(double X, double Y)>? ReadAimOrigin { get; set; }
    public Action<int>? FaceAim { get; set; }
    public Action? TogglePauseMenu { get; set; }
    public Action<UIEdgeInsets, CGSize>? ApplyHudInsets { get; set; }
    private bool pauseRequested;
    private TouchScene activeScene = TouchScene.Menu;

    public GameControls(InputProfile profile)
    {
        this.profile = profile;
        foreach (var (id, _, fallback) in InputProfile.TouchBindings)
            bindings[id] = SdlInput.Parse(profile.Get(id, fallback));
        controllerBindings = InputProfile.ControllerButtons
            .Select(name => SdlInput.Parse(profile.Get($"Controller {name}"))).ToArray();
        controllerAim = profile.Get("Stick") == "Mouse aim";
        backgroundObserver = NSNotificationCenter.DefaultCenter.AddObserver(
            UIApplication.WillResignActiveNotification, _ =>
            {
                Release();
                StopTextInput();
            });
        timer = NSTimer.CreateRepeatingScheduledTimer(TimeSpan.FromSeconds(1.0 / 60), _ => Update());
    }

    private void Update()
    {
        if (UIApplication.SharedApplication.ApplicationState != UIApplicationState.Active)
            return;

        var handle = SdlInput.GameWindow();
        if (handle == IntPtr.Zero)
            return;

        var window = Runtime.GetNSObject<UIWindow>(handle);
        var view = window?.RootViewController?.View;
        if (window is null || view is null)
            return;

        if (view.Bounds.Width > 0 && view.Bounds.Height > 0)
            PocketGameBridge.UpdateInsets((double)(view.SafeAreaInsets.Left / view.Bounds.Width),
                (double)(view.SafeAreaInsets.Top / view.Bounds.Height), (double)(view.SafeAreaInsets.Right / view.Bounds.Width),
                (double)(view.SafeAreaInsets.Bottom / view.Bounds.Height));
        if (view != gameView)
        {
            Release();
            StopTextInput();
            RemoveSurface();
            RemoveKeyboardButton();
            gameView = view;
            bool touchEnabled = profile.Get("Touch", "On") != "Off";
            if (!homeGestureDeferred && touchEnabled)
            {
                previousHomeIndicatorHint = SdlInput.DeferHomeGesture();
                homeGestureDeferred = true;
            }
            if (touchEnabled)
            {
                desktopInputSerial = SdlInput.DesktopInputSerial();
                SdlInput.ObserveDesktopInput(true);
                surface = new TouchSurface(view.Bounds, view, bindings,
                    profile.Get("Pointer", ReadTouchScene is null ? "Tap and drag" : "Aim only"),
                    ReadTouchScene is not null, ReadAimOrigin, Sync, RestoreTouchControls,
                    TogglePauseMenu is null ? null : () => pauseRequested = true, profile, action => requestedUtility = action);
                view.AddSubview(surface);
            }
            AddKeyboardButton(view);
        }

        PocketDiagnostics.FirstFrame(SdlInput.FrameSerial());
        UpdateDisplay?.Invoke();
        ApplyHudInsets?.Invoke(window.SafeAreaInsets, window.Bounds.Size);
        if (pauseRequested)
        {
            pauseRequested = false;
            if (CustomControls.IsPocket(profile.Get("ControlStyle")) && activeScene is TouchScene.Gameplay or TouchScene.Inventory) OpenPocketPause();
            else TogglePauseMenu?.Invoke();
        }
        requestedUtility ??= PocketGameBridge.TakeNativeUtility();
        if (requestedUtility is { } request)
        {
            requestedUtility = null;
            if (request == "QuickHeal") Pulse(profile.Get("Heal", "H"));
            else if (request == "QuickMana") Pulse("J");
            else if (request == "QuickBuff") Pulse("B");
            else if (request == "ShowKeyboard") ToggleKeyboard(null, EventArgs.Empty);
            else if (request == "EditControls") OpenControlEditor();
            else if (request is "PointerTrackpad" or "PointerDirect")surface?.SetNativePointerMode(request=="PointerTrackpad");
            else if (request == "Pause") pauseRequested = true;
        }

        activeScene = ReadTouchScene?.Invoke() ?? TouchScene.Gameplay;
        if(sourceControlPanel is null&&surface is not null&&PocketGameBridge.NativeUiRoot is not null&&CustomControls.IsPocket(profile.Get("ControlStyle"))&&gameView is { } sourceView) {
            sourceControlPanel=PocketNativePanel.Pause(sourceView.Bounds,sourceView.Window?.RootViewController,command=>{
                if(command is "source-ready" or "source-unavailable"){surface?.SetSourceOwnership(command=="source-ready");return true;}return false;
            },initialPage:"game",kind:"live-controls");
            sourceView.InsertSubviewBelow(sourceControlPanel, surface);
            if (keyboardButton is not null) sourceView.BringSubviewToFront(keyboardButton);
            foreach (var utility in utilityButtons) sourceView.BringSubviewToFront(utility);
        }
        var selectionRequest = PocketGameBridge.NativeSelectionRequested();
        if (selectionPanel is null && pausePanel is null && controlEditor is null && selectionRequest is not null && selectionRequest != failedSelection && CustomControls.IsPocket(profile.Get("ControlStyle")) && gameView is { } selectionView) {
            Release(); StopTextInput();
            selectionPanel = PocketNativePanel.Pause(selectionView.Bounds, selectionView.Window?.RootViewController, command => {
                if (command is "native-dismiss" or "native-unavailable") {
                    if (command == "native-unavailable") failedSelection = selectionRequest;
                    selectionPanel?.RemoveFromSuperview(); selectionPanel?.Dispose(); selectionPanel = null;
                    return true;
                }
                return command == "native-ready";
            }, initialPage: "selection");
            selectionView.AddSubview(selectionPanel);
        }
        surface?.SetScene(activeScene);
        surface?.RefreshGameArtwork();
        if (pausePanel is null && controlEditor is null && activeScene == TouchScene.Options && CustomControls.IsPocket(profile.Get("ControlStyle")) && PocketGameBridge.NativeMenuRequested()) OpenPocketPause();
        if (pausePanel is not null)
        {
            if (activeScene == TouchScene.Options) pauseEnteredOptions = true;
            else if (pauseEnteredOptions || Environment.TickCount64 - pauseOpenedAt > 3000) ClosePocketPause(resume: false);
        }
        var observed = SdlInput.DesktopInputSerial();
        if (surface is { } overlay && desktopInputSerial != observed)
        {
            desktopInputSerial = observed;
            if (!overlay.HasTouches)
                overlay.SetControlsVisible(false);
        }
        if (controlEditor is null) UpdateTextInput();
        UpdateUtilityVisibility();
        if (keyboardLeading is { } leading)
        {
            // The left cutout can cover the icon once it rises above the keyboard.
            var visible = view.KeyboardLayoutGuide.LayoutFrame.Height > view.SafeAreaInsets.Bottom + 8;
            var inset = visible ? Math.Max(14, (double)view.SafeAreaInsets.Left + 8) : 14;
            if (leading.Constant != (nfloat)inset)
                leading.Constant = (nfloat)inset;
        }
        Sync();
    }

    private void UpdateUtilityVisibility()
    {
        var editing = controlEditor is not null || pausePanel is not null || selectionPanel is not null;
        // Keep menu pointer input alive, but draw no game controls over the
        // title/character/world menus. A real text field can still use its IME.
        if (keyboardButton is not null) keyboardButton.Hidden = editing || (activeScene == TouchScene.Menu && !textInputActive);
        foreach (var utility in utilityButtons)
            utility.Hidden = editing || activeScene == TouchScene.Menu;
    }

    private void AddKeyboardButton(UIView view)
    {
        var button = UIButton.FromType(UIButtonType.System);
        button.TranslatesAutoresizingMaskIntoConstraints = false;
        button.BackgroundColor = UIColor.FromRGBA(0.07f, 0.09f, 0.13f, 0.8f);
        button.Layer.CornerRadius = 12;
        button.TintColor = UIColor.White;
        button.IsAccessibilityElement = true;
        if (OperatingSystem.IsIOSVersionAtLeast(17))
            view.KeyboardLayoutGuide.UsesBottomSafeArea = false;
        view.AddSubview(button);
        keyboardLeading = button.LeadingAnchor.ConstraintEqualTo(view.LeadingAnchor, 14);
        NSLayoutConstraint.ActivateConstraints(
        [
            keyboardLeading,
            button.BottomAnchor.ConstraintEqualTo(view.KeyboardLayoutGuide.TopAnchor, -8),
            button.WidthAnchor.ConstraintEqualTo(KeyboardButtonHeight),
            button.HeightAnchor.ConstraintEqualTo(KeyboardButtonHeight)
        ]);
        keyboardButton = button;
        if (CustomControls.IsPocket(profile.Get("ControlStyle")))
        {
            button.Layer.CornerRadius = KeyboardButtonHeight / 2;
            button.Layer.BorderWidth = 1;
            button.Layer.BorderColor = UIColor.FromWhiteAlpha(1, 0.28f).CGColor;
            button.AccessibilityLabel = "Pocket controls menu";
            button.ShowsMenuAsPrimaryAction = true;

            var logo = UIImage.FromBundle("Assets/PocketLauncher/pocket-launcher.png");
            var badge = new UIImageView(logo ?? UIImage.GetSystemImage("gearshape"))
            {
                TranslatesAutoresizingMaskIntoConstraints = false,
                ContentMode = UIViewContentMode.ScaleAspectFit,
                UserInteractionEnabled = false
            };
            badge.Layer.CornerRadius = 11;
            badge.ClipsToBounds = true;
            button.AddSubview(badge);
            NSLayoutConstraint.ActivateConstraints([
                badge.CenterXAnchor.ConstraintEqualTo(button.CenterXAnchor),
                badge.CenterYAnchor.ConstraintEqualTo(button.CenterYAnchor),
                badge.WidthAnchor.ConstraintEqualTo(22),
                badge.HeightAnchor.ConstraintEqualTo(22)]);
            UpdateKeyboardButton();
            return;
        }

        button.TouchUpInside += ToggleKeyboard;
        var previous = button;
        foreach (var (symbol, label, action) in new (string, string, Action)[]
        {
            ("cursorarrow.rays", "Toggle smart cursor", () => Pulse(profile.Get("SmartCursor", "Left Ctrl"))),
            ("map", "Toggle minimap", () => Pulse(profile.Get("Minimap", "Tab"))),
            ("gearshape", "Edit custom controls", OpenControlEditor)
        })
        {
            bool editor = symbol == "gearshape";
            var utility = UIButton.FromType(UIButtonType.System);
            if (editor) utility.AccessibilityIdentifier = "touch-controls-editor";
            utility.TranslatesAutoresizingMaskIntoConstraints = false;
            utility.BackgroundColor = button.BackgroundColor; utility.Layer.CornerRadius = 12;
            utility.TintColor = UIColor.White; utility.AccessibilityLabel = label;
            utility.SetImage(UIImage.GetSystemImage(symbol), UIControlState.Normal);
            utility.TouchUpInside += (_, _) => action(); view.AddSubview(utility);
            NSLayoutConstraint.ActivateConstraints([
                utility.LeadingAnchor.ConstraintEqualTo(previous.TrailingAnchor, 8),
                utility.TopAnchor.ConstraintEqualTo(button.TopAnchor),
                utility.WidthAnchor.ConstraintEqualTo(KeyboardButtonHeight),
                utility.HeightAnchor.ConstraintEqualTo(KeyboardButtonHeight)]);
            utilityButtons.Add(utility); previous = utility;
        }
        UpdateKeyboardButton();
    }

    private void RemoveKeyboardButton()
    {
        foreach (var utility in utilityButtons) { utility.RemoveFromSuperview(); utility.Dispose(); }
        utilityButtons.Clear();
        if (keyboardButton is not { } button)
            return;
        button.TouchUpInside -= ToggleKeyboard;
        button.RemoveFromSuperview();
        button.Dispose();
        keyboardButton = null;
        keyboardLeading = null;
    }

    private void ToggleKeyboard(object? sender, EventArgs e)
    {
        if (textInputActive)
        {
            StopTextInput();
            // Keep it hidden while the current in-game field still requests input.
            keyboardDismissed = true;
            lastTextInputRequest = Environment.TickCount64;
        }
        else
        {
            keyboardDismissed = false;
            keyboardOpenedManually = textInputActive = SdlInput.SetTextInput(true);
            UpdateKeyboardButton();
        }
    }

    private void UpdateKeyboardButton()
    {
        if (keyboardButton is not { } button)
            return;
        var keyboardTitle = textInputActive ? "Hide Keyboard" : "Show Keyboard";
        var keyboardIcon = UIImage.GetSystemImage(textInputActive ? "keyboard.chevron.compact.down" : "keyboard");
        if (button.ShowsMenuAsPrimaryAction)
        {
            button.Menu = UIMenu.Create([
                UIAction.Create(keyboardTitle, keyboardIcon, null, _ => ToggleKeyboard(this, EventArgs.Empty)),
                UIAction.Create("Edit control layout", UIImage.GetSystemImage("gearshape"), null, _ => OpenControlEditor())
            ]);
            return;
        }

        button.AccessibilityLabel = keyboardTitle;
        button.SetImage(keyboardIcon, UIControlState.Normal);
    }

    private void UpdateTextInput()
    {
        var now = Environment.TickCount64;
        if (ReadTextInput?.Invoke() == true)
        {
            lastTextInputRequest = now;
            if (!textInputActive && !keyboardDismissed)
            {
                textInputActive = SdlInput.SetTextInput(true);
                UpdateKeyboardButton();
            }
        }
        else if (now - lastTextInputRequest >= 250)
        {
            keyboardDismissed = false;
            // Terraria can briefly clear WritingText while a field is still active.
            if (textInputActive && !keyboardOpenedManually)
                StopTextInput();
        }
    }

    private void StopTextInput()
    {
        if (textInputActive)
            SdlInput.SetTextInput(false);
        textInputActive = false;
        keyboardOpenedManually = false;
        keyboardDismissed = false;
        UpdateKeyboardButton();
    }

    private void RemoveSurface()
    {
        controlEditor?.RemoveFromSuperview(); controlEditor?.Dispose(); controlEditor = null;
        sourceControlPanel?.RemoveFromSuperview();sourceControlPanel?.Dispose();sourceControlPanel=null;
        if (surface is not null)
            SdlInput.ObserveDesktopInput(false);
        surface?.RemoveFromSuperview();
        surface?.Dispose();
        surface = null;
    }

    private void RestoreTouchControls()
    {
        desktopInputSerial = SdlInput.DesktopInputSerial();
        surface?.SetControlsVisible(true);
    }

    private void Pulse(string hotkey)
    {
        try { queuedPulses.UnionWith(Hotkey.Parse(hotkey, SdlInput.Parse)); Sync(); }
        catch (FormatException error) { ShowControlToast(error.Message); }
    }

    // Reuse the exact in-game layout and editor in the launcher without starting
    // a game, observing devices, or injecting any SDL input.
    internal static List<EditorControl> LauncherEditorSnapshot(UIView view, InputProfile profile, bool terraria)
    {
        var bindings = InputProfile.TouchBindings.ToDictionary(binding => binding.Id,
            binding => SdlInput.Parse(profile.Get(binding.Id, binding.Default)));
        using var preview = new TouchSurface(view.Bounds, view, bindings,
            profile.Get("Pointer", terraria ? "Aim only" : "Tap and drag"), terraria, null,
            () => { }, () => { }, () => { }, profile);
        preview.UserInteractionEnabled = false;
        view.AddSubview(preview);
        preview.SetNeedsLayout();
        preview.LayoutIfNeeded();
        var snapshot = preview.EditorSnapshot();
        preview.RemoveFromSuperview();
        return snapshot;
    }

    private void OpenPocketPause(string initialPage = "pause")
    {
        if (gameView is not { } view || pausePanel is not null || TogglePauseMenu is null) return;
        if (PocketGameBridge.NativeUiRoot is null) { TogglePauseMenu(); return; }
        Release(); StopTextInput();
        surface?.SetControlsVisible(false);
        if (keyboardButton is not null) keyboardButton.Hidden = true;
        foreach (var utility in utilityButtons) utility.Hidden = true;
        // Snapshot the rendered world, not the engine's options widgets.
        pauseSnapshot = view.SnapshotView(afterScreenUpdates: true);
        if (pauseSnapshot is not null) { pauseSnapshot.Frame = view.Bounds; pauseSnapshot.AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight; view.AddSubview(pauseSnapshot); }
        pauseOpenedAt = Environment.TickCount64; pauseEnteredOptions = false;
        pausePanel = PocketNativePanel.Pause(view.Bounds, view.Window?.RootViewController, command =>
        {
            if (command == "native-dismiss") { ClosePocketPause(resume: false); return true; }
            if (command == "native-ready") { pauseSnapshot?.RemoveFromSuperview(); pauseSnapshot?.Dispose(); pauseSnapshot = null; return true; }
            if (command == "native-unavailable") { if (ReadTouchScene?.Invoke() != TouchScene.Options) TogglePauseMenu?.Invoke(); ClosePocketPause(resume: false); ShowControlToast("Native gameplay assets or PocketUIBridge are unavailable."); return true; }
            if (command == "resume") { ClosePocketPause(resume: true); return true; }
            if (command == "controls") { ClosePocketPause(resume: true); OpenControlEditor(); return true; }
            if (command == "settings") { ClosePocketPause(resume: false); return true; }
            if (command == "achievements")
            {
                if (!PocketGameBridge.OpenAchievements()) { ShowControlToast("PocketUIBridge is not responding."); return false; }
                ClosePocketPause(resume: false); return true;
            }
            if (command == "save-exit")
            {
                if (PocketGameBridge.SaveAndExit()) return true;
                ShowControlToast("PocketUIBridge is not responding. Open game Settings to save and exit."); return false;
            }
            return false;
        },initialPage:initialPage);
        view.AddSubview(pausePanel);
    }

    private void ClosePocketPause(bool resume)
    {
        pausePanel?.RemoveFromSuperview(); pausePanel?.Dispose(); pausePanel = null;
        pauseSnapshot?.RemoveFromSuperview(); pauseSnapshot?.Dispose(); pauseSnapshot = null;
        if (resume) TogglePauseMenu?.Invoke();
        surface?.SetControlsVisible(true); UpdateUtilityVisibility();
    }

    private void OpenControlEditor()
    {
        if (gameView is not { } view || controlEditor is not null) return;
        if(CustomControls.IsPocket(profile.Get("ControlStyle"))&&PocketGameBridge.NativeUiRoot is not null){OpenPocketPause("controls");return;}
        Release(); StopTextInput();
        if (surface is null)
        {
            surface = new TouchSurface(view.Bounds, view, bindings,
                profile.Get("Pointer", ReadTouchScene is null ? "Tap and drag" : "Aim only"),
                ReadTouchScene is not null, ReadAimOrigin, Sync, RestoreTouchControls,
                TogglePauseMenu is null ? null : () => pauseRequested = true, profile, action => requestedUtility = action);
            view.AddSubview(surface);
        }
        surface.LayoutIfNeeded();
        void Close()
        {
            controlEditor?.RemoveFromSuperview(); controlEditor?.Dispose(); controlEditor = null;
            surface.ReloadLayout(); surface.Hidden = false; surface.SetControlsVisible(true);
            if (keyboardButton is not null) view.BringSubviewToFront(keyboardButton);
            foreach (var utility in utilityButtons) view.BringSubviewToFront(utility);
            UpdateUtilityVisibility();
        }
        bool Save(List<ControlPlacement> items)
        {
            try
            {
                profile.Save(CustomControls.StorageKey(profile.Get("ControlStyle")), CustomControls.Write(items));
                if (profile.Get("Touch", "On") == "Off") profile.Save("Touch", "On");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { ShowControlToast("Couldn't save controls: " + error.Message); return false; }
            Close(); ShowControlToast("Custom keybinds saved"); return true;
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
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { ShowControlToast("Couldn't save controls: " + error.Message); return false; }
            Close(); ShowControlToast("Custom keybinds saved"); return true;
        }
        controlEditor = CustomControls.IsPocket(profile.Get("ControlStyle"))
            ? PocketNativePanel.Editor(view.Bounds, surface.EditorSnapshot(), view.Window?.RootViewController, profile, SavePocket, Close)
            : new ControlEditor(view.Bounds, surface.EditorSnapshot(), () => view.Window?.RootViewController, text => Hotkey.Parse(text, SdlInput.Parse), Save);
        surface.Hidden = true;
        if (keyboardButton is not null) keyboardButton.Hidden = true;
        foreach (var utility in utilityButtons) utility.Hidden = true;
        view.AddSubview(controlEditor); view.BringSubviewToFront(controlEditor);
    }

    private void ShowControlToast(string message)
    {
        if (gameView is not { } view) return;
        var width = Math.Min(360, (double)view.Bounds.Width - 32);
        var label = new UILabel(new CGRect((view.Bounds.Width - width) / 2, view.SafeAreaInsets.Top + 16, width, 48))
        {
            Text = message, TextColor = UIColor.White, TextAlignment = UITextAlignment.Center,
            Font = UIFont.SystemFontOfSize(14, UIFontWeight.Semibold), Lines = 2,
            BackgroundColor = UIColor.FromRGBA(.08f, .12f, .18f, .96f),
            AutoresizingMask = UIViewAutoresizing.FlexibleLeftMargin | UIViewAutoresizing.FlexibleRightMargin
        };
        label.Layer.CornerRadius = 12; label.ClipsToBounds = true;
        view.AddSubview(label); view.BringSubviewToFront(label);
        UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new NSString(message));
        NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(2.5), _ => { label.RemoveFromSuperview(); label.Dispose(); });
    }

    private void Sync()
    {
        if (UIApplication.SharedApplication.ApplicationState != UIApplicationState.Active)
            return;

        if (controlEditor is not null) return;
        wanted.Clear();
        wanted.UnionWith(queuedPulses); queuedPulses.Clear();
        heldImmediately.Clear();
        var aimFacing = surface?.CollectBindings(wanted, heldImmediately) ?? 0;
        if (aimFacing != 0)
            FaceAim?.Invoke(aimFacing);
        if (controllerAim || controllerBindings.Any(binding => binding != 0))
        {
            foreach (var controller in GCController.Controllers)
            {
                if (controller.ExtendedGamepad is not { } pad)
                    continue;

                if (controllerAim)
                {
                    var x = pad.RightThumbstick.XAxis.Value;
                    var y = pad.RightThumbstick.YAxis.Value;
                    if (x * x + y * y > 0.04f)
                        SdlInput.MovePointer(x * 0.015f, -y * 0.015f, true);
                }

                ReadOnlySpan<GCControllerButtonInput?> buttons =
                [
                    pad.ButtonA, pad.ButtonB, pad.ButtonX, pad.ButtonY, pad.LeftShoulder,
                    pad.RightShoulder, pad.LeftTrigger, pad.RightTrigger, pad.DPad.Up,
                    pad.DPad.Down, pad.DPad.Left, pad.DPad.Right, pad.LeftThumbstickButton,
                    pad.RightThumbstickButton, pad.ButtonMenu
                ];
                for (var i = 0; i < controllerBindings.Length; i++)
                    if (controllerBindings[i] != 0 && buttons[i]?.IsPressed == true)
                        wanted.Add(controllerBindings[i]);
            }
        }

        // FNA polls SDL state. Give the game a frame to observe a short press.
        var frame = SdlInput.FrameSerial();
        released.Clear();
        foreach (var (binding, pressedFrame) in sent)
            if (!wanted.Contains(binding) && (frame != pressedFrame || immediateRelease.Contains(binding)))
                released.Add(binding);

        foreach (var binding in released)
        {
            SdlInput.Send(binding, false);
            sent.Remove(binding);
        }

        foreach (var binding in wanted)
            if (sent.TryAdd(binding, frame))
                SdlInput.Send(binding, true);

        immediateRelease.Clear();
        immediateRelease.UnionWith(heldImmediately);
    }

    private void Release()
    {
        queuedPulses.Clear();
        surface?.ResetActiveTouches();
        surface?.ClearTouches();
        foreach (var binding in sent.Keys)
            SdlInput.Send(binding, false);
        sent.Clear();
        immediateRelease.Clear();
    }

    public void Dispose()
    {
        timer.Invalidate();
        timer.Dispose();
        NSNotificationCenter.DefaultCenter.RemoveObserver(backgroundObserver);
        backgroundObserver.Dispose();
        Release();
        StopTextInput();
        RemoveSurface();
        RemoveKeyboardButton();
        pausePanel?.RemoveFromSuperview(); pausePanel?.Dispose(); pausePanel = null;
        pauseSnapshot?.RemoveFromSuperview(); pauseSnapshot?.Dispose(); pauseSnapshot = null;
        selectionPanel?.RemoveFromSuperview(); selectionPanel?.Dispose(); selectionPanel = null;
        if (homeGestureDeferred)
            SdlInput.RestoreHomeGesture(previousHomeIndicatorHint);
    }

    private sealed class TouchSurface : UIView
    {
        private const string MoveStick = "Move stick";
        private const string AimStick = "Aim stick";
        private const string Pointer = "Pointer";
        private const string HudPointer = "HUD pointer";
        private const string AimMode = "Aim mode";
        private const string Pause = "Pause";
        private static readonly string[] ActionIds = ["Use", "Interact", "Jump", "Inventory", "Heal", "Map"];

        private readonly IReadOnlyDictionary<string, int> bindings;
        private readonly UIView renderView;
        private string pointerMode;
        private readonly InputProfile inputProfile;
        private List<ControlPlacement> placements = [];
        private readonly Dictionary<string, UILabel> customButtons = [];
        private readonly Dictionary<string, int[]> customBindings = [];
        private readonly bool twinStick;
        private readonly Action changed;
        private readonly Action restoreTouchControls;
        private readonly Func<(double X, double Y)>? readAimOrigin;
        private readonly Dictionary<IntPtr, Contact> contacts = [];
        private readonly HashSet<IntPtr> activeTouches = [];
        public bool HasTouches => activeTouches.Count != 0;
        private readonly Stick movement;
        private readonly Stick aim;
        private readonly UILabel aimMode;
        private readonly UILabel pause;
        private readonly Action? requestPause;
        private readonly Action<string>? requestUtility;
        private readonly UILabel[] buttons;
        private TouchScene scene = TouchScene.Gameplay;
        private bool Gameplay => scene == TouchScene.Gameplay;
        private bool aimAndUse = true;
        private bool controlsVisible = true;
        private bool sourceOwned;
        public void SetNativePointerMode(bool trackpad){ClearTouches();pointerMode=trackpad?"Trackpad":"Aim only";}
        public void SetSourceOwnership(bool owned){if(sourceOwned==owned)return;ClearTouches();sourceOwned=owned;UpdateVisibility();SetNeedsLayout();}

        private readonly record struct Contact(string Target, CGPoint Position, InventoryPress? Press = null);
        private bool pendingInventoryTap;
        private bool pendingInventoryRightTap;

        public TouchSurface(CGRect frame, UIView renderView, IReadOnlyDictionary<string, int> bindings, string pointerMode,
            bool twinStick, Func<(double X, double Y)>? readAimOrigin, Action changed,
            Action restoreTouchControls, Action? requestPause, InputProfile inputProfile, Action<string>? requestUtility = null) : base(frame)
        {
            this.bindings = bindings;
            this.inputProfile = inputProfile;
            this.renderView = renderView;
            this.pointerMode = pointerMode;
            this.twinStick = twinStick;
            scene = twinStick ? TouchScene.Menu : TouchScene.Gameplay;
            this.readAimOrigin = readAimOrigin;
            this.changed = changed;
            this.restoreTouchControls = restoreTouchControls;
            this.requestPause = requestPause; this.requestUtility = requestUtility;
            BackgroundColor = UIColor.Clear;
            MultipleTouchEnabled = true;
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
            movement = new Stick("Move");
            aim = new Stick("Aim");
            AddSubview(movement);
            AddSubview(aim);
            aimMode = AddBadge("Aim + use");
            pause = AddBadge("Pause");
            buttons = ActionIds.Select(AddBadge).ToArray();
            ReloadLayout();
            UpdateVisibility();
        }

        private UILabel AddBadge(string text)
        {
            var label = Badge(text);
            AddSubview(label);
            return label;
        }

        private static UILabel Badge(string text)
        {
            var label = new UILabel
            {
                Text = text, TextAlignment = UITextAlignment.Center,
                Font = UIFont.SystemFontOfSize(12, UIFontWeight.Semibold), TextColor = UIColor.White,
                AdjustsFontSizeToFitWidth = true, MinimumScaleFactor = 0.72f,
                BackgroundColor = UIColor.FromRGBA(0.07f, 0.09f, 0.13f, 0.62f),
                UserInteractionEnabled = false, IsAccessibilityElement = false
            };
            label.Layer.BorderColor = UIColor.White.ColorWithAlpha(0.4f).CGColor;
            label.Layer.BorderWidth = 1;
            label.ClipsToBounds = true;
            return label;
        }

        public override void LayoutSubviews()
        {
            base.LayoutSubviews();
            var inset = SafeAreaInsets;
            var size = (nfloat)Math.Clamp((double)Bounds.Height * 0.15, 52, 68);
            var stickSize = (nfloat)Math.Clamp((double)Bounds.Height * 0.33, 96, 144);
            var bottom = Bounds.Height - inset.Bottom - 20;
            var left = inset.Left + 20;
            var right = Bounds.Width - inset.Right - 20;
            var moveBottom = left < 58 ? bottom - KeyboardButtonHeight : bottom;
            movement.Frame = new CGRect(left, moveBottom - stickSize, stickSize, stickSize);
            aim.Frame = new CGRect(right - stickSize, bottom - stickSize, stickSize, stickSize);

            var actionBottom = twinStick ? bottom - stickSize - 8 : bottom;
            for (var index = 0; index < buttons.Length; index++)
            {
                var columns = twinStick ? 3 : 2;
                var column = index % columns;
                var row = index / columns;
                buttons[index].Frame = new CGRect(right - (columns - column) * (size + 6) + 6,
                    actionBottom - (row + 1) * (size + 6) + 6, size, size);
                buttons[index].Layer.CornerRadius = size / 2;
            }

            aimMode.Frame = new CGRect(left, moveBottom - stickSize - 56, 104, 46);
            aimMode.Layer.CornerRadius = 23;
            pause.Frame = new CGRect(left, inset.Top + 62, 64, 46);
            pause.Layer.CornerRadius = 23;
            var area = SafeAreaLayoutGuide.LayoutFrame;
            foreach (var item in placements)
            {
                var widget = Widget(item.Id);
                if (widget is null) continue;
                var widgetSize = ControlAppearance.Size(item, item.Custom ? new CGSize(56, 56) : widget.Frame.Size, area.Size);
                var center = CustomControls.Center(item, (double)area.X, (double)area.Y,
                    (double)area.Width, (double)area.Height, (double)widgetSize.Width, (double)widgetSize.Height);
                widget.Frame = new CGRect(center.X - widgetSize.Width / 2, center.Y - widgetSize.Height / 2, widgetSize.Width, widgetSize.Height);
                if (CustomControls.IsPocket(inputProfile.Get("ControlStyle")))
                {
                    if (widget is Stick stick) stick.ControlStyle = item;
                    widget.LayoutIfNeeded(); ControlAppearance.Apply(widget, item);
                }
            }
            if (sourceOwned)
            {
                var width = (nfloat)68;
                var height = (nfloat)44;
                for (var index = 0; index < 2; index++)
                {
                    var sizeX = width + (index == 1 ? 12 : 0);
                    buttons[index].Frame = new CGRect(right - sizeX, inset.Top + Bounds.Height * 0.30 + index * (height + 6), sizeX, height);
                    buttons[index].Layer.CornerRadius = 12;
                }
            }
            UpdateSticks();
        }

        public void SetScene(TouchScene active)
        {
            if (scene == active)
                return;
            scene = active;
            ClearTouches();
            UpdateVisibility();
        }

        public void SetControlsVisible(bool visible)
        {
            if (controlsVisible == visible)
                return;
            controlsVisible = visible;
            if (!visible)
                ClearTouches();
            UpdateVisibility();
        }

        private void UpdateVisibility()
        {
            if (sourceOwned)
            {
                movement.Hidden = aim.Hidden = aimMode.Hidden = pause.Hidden = true;
                for (var index = 0; index < buttons.Length; index++)
                    buttons[index].Hidden = index >= 2 || !controlsVisible ||
                        scene is not (TouchScene.Gameplay or TouchScene.Inventory) || bindings[ActionIds[index]] == 0;
                foreach (var button in customButtons.Values) button.Hidden = true;
                return;
            }
            movement.Hidden = !controlsVisible || (!Gameplay && !InventoryEnabled(MoveStick)) || Removed(MoveStick);
            aim.Hidden = !controlsVisible || (!Gameplay && !InventoryEnabled(AimStick)) || !twinStick || Removed(AimStick);
            aimMode.Hidden = !controlsVisible || !twinStick || Removed(AimMode) || (!Gameplay && !InventoryEnabled(AimMode));
            pause.Hidden = !controlsVisible || Removed(Pause) || requestPause is null ||
                !(Gameplay || scene == TouchScene.Options || InventoryEnabled(Pause));
            pause.Text = scene == TouchScene.Options ? "Back" : "Pause";
            foreach (var (id, button) in customButtons)
                button.Hidden = !controlsVisible || scene == TouchScene.Menu || Removed(id) ||
                    (CustomControls.IsPocket(inputProfile.Get("ControlStyle")) && scene == TouchScene.Inventory && placements.FirstOrDefault(x => x.Id == id)?.ShowWhenInventory == false);
            for (var index = 0; index < buttons.Length; index++)
                buttons[index].Hidden = !controlsVisible || Removed(ActionIds[index]) ||
                    (!customBindings.ContainsKey(ActionIds[index]) && bindings[ActionIds[index]] == 0) ||
                    (!Gameplay && !InventoryEnabled(ActionIds[index]));
        }

        private bool InventoryEnabled(string id) => scene == TouchScene.Inventory &&
            (CustomControls.IsPocket(inputProfile.Get("ControlStyle"))
                ? placements.FirstOrDefault(x => x.Id == id)?.ShowWhenInventory == true
                : id is "Inventory" or "Pause");

        private bool Removed(string id) => placements.Any(x => x.Id == id && x.Hidden);

        private UIView? Widget(string id) => id switch
        {
            MoveStick => movement, AimStick => aim, AimMode => aimMode, Pause => pause,
            _ => Array.IndexOf(ActionIds, id) is var index && index >= 0 ? buttons[index] : customButtons.GetValueOrDefault(id)
        };

        public void ReloadLayout()
        {
            ClearTouches();
            foreach (var button in customButtons.Values) { button.RemoveFromSuperview(); button.Dispose(); }
            customButtons.Clear(); customBindings.Clear();
            var pocket = CustomControls.IsPocket(inputProfile.Get("ControlStyle"));
            var stored = pocket
                ? CustomControls.PocketStored(inputProfile, CustomControls.ActivePocketPreset(inputProfile))
                : inputProfile.Get(CustomControls.StorageKey(inputProfile.Get("ControlStyle")));
            placements = pocket ? CustomControls.PocketLayout(stored) : CustomControls.Read(stored);
            foreach (var item in placements)
            {
                if (item.Binding.Length == 0 && item.Action.Length > 0) customBindings[item.Id] = [];
                if (item.Binding.Length > 0)
                {
                    try { customBindings[item.Id] = Hotkey.Parse(item.Binding, SdlInput.Parse); }
                    catch (FormatException) { }
                }
                if (item.Custom && !item.Hidden)
                {
                    var badge = AddBadge(item.Label); badge.Frame = new CGRect(0, 0, 56, 56); badge.Layer.CornerRadius = 28;
                    badge.Lines = 2; badge.MinimumScaleFactor = .5f;
                    customButtons[item.Id] = badge;
                }
                else if (Array.IndexOf(ActionIds, item.Id) is var index && index >= 0 && item.Label.Length > 0)
                    buttons[index].Text = item.Label;
            }
            SetNeedsLayout(); UpdateVisibility();
        }

        public List<EditorControl> EditorSnapshot()
        {
            var result = new List<EditorControl>();
            var area = SafeAreaLayoutGuide.LayoutFrame;
            foreach (var id in new[] { MoveStick, AimStick, AimMode, Pause }.Concat(ActionIds))
            {
                var widget = Widget(id)!;
                var saved = placements.FirstOrDefault(x => x.Id == id);
                var center = CustomControls.Normalize((double)widget.Frame.GetMidX(), (double)widget.Frame.GetMidY(),
                    (double)area.X, (double)area.Y, (double)area.Width, (double)area.Height,
                    (double)widget.Frame.Width, (double)widget.Frame.Height);
                var fallback = InputProfile.TouchBindings.FirstOrDefault(x => x.Id == id).Default ?? "";
                result.Add(new EditorControl(saved is not null ? saved with { } : new ControlPlacement
                { Id = id, Label = widget is UILabel label ? label.Text ?? id : id, Binding = inputProfile.Get(id, fallback), X = center.X, Y = center.Y },
                    widget.Frame.Size, ActionIds.Contains(id)));
            }
            result.AddRange(placements.Where(x => x.Custom).Select(x => new EditorControl(x with { }, ControlAppearance.Size(x, new CGSize(56, 56), area.Size), true)));
            return result;
        }

        public override UIView? HitTest(CGPoint point, UIEvent? uievent)
        {
            if (uievent?.Type != UIEventType.Touches)
                return null;
            var touches = uievent.AllTouches?.ToArray<UITouch>();
            if (touches is { Length: > 0 } && touches.All(touch => !IsDirectTouch(touch)))
                return null;
            return PointInside(point, uievent) && (!sourceOwned || TargetAt(point) is not null) ? this : null;
        }

        private static bool IsDirectTouch(UITouch touch) =>
            touch.Type is UITouchType.Direct or UITouchType.Stylus;

        public override void TouchesBegan(NSSet touches, UIEvent? evt)
        {
            foreach (var touch in touches.ToArray<UITouch>())
            {
                if (!IsDirectTouch(touch))
                    continue;
                activeTouches.Add(touch.Handle);
                restoreTouchControls();
                var point = touch.LocationInView(this);
                var target = TargetAt(point);
                if (target is null || contacts.Values.Any(contact => contact.Target == target))
                    continue;
                if (scene == TouchScene.Inventory && target == Pointer && PocketGameBridge.MobileInventoryActive()) {
                    contacts[touch.Handle] = new Contact("Native inventory",point);
                    SendInventoryContact(touch.Handle,"down",point);continue;
                }
                var press = scene == TouchScene.Inventory && target == Pointer
                    ? new InventoryPress(Environment.TickCount64, (double)point.X, (double)point.Y) : null;
                contacts[touch.Handle] = new Contact(target, point, press);

                if (!HasAim() && (target == HudPointer ||
                    (target == Pointer && (!Gameplay || pointerMode != "Trackpad"))))
                    MovePointer(point);
            }
            UpdateSticks();
            changed();
        }

        private string? TargetAt(CGPoint point)
        {
            // Custom buttons are drawn above the standard overlay; hit-test in
            // the same order so a button works exactly where it is displayed.
            foreach (var (id, button) in customButtons.Reverse())
                if (!button.Hidden && button.Frame.Contains(point)) return id;
            if (!movement.Hidden && movement.Contains(point))
                return MoveStick;
            if (!aim.Hidden && aim.Contains(point))
                return AimStick;
            if (!aimMode.Hidden && aimMode.Frame.Contains(point))
                return AimMode;
            if (!pause.Hidden && pause.Frame.Contains(point))
                return Pause;
            for (var index = 0; index < buttons.Length; index++)
                if (!buttons[index].Hidden && buttons[index].Frame.Contains(point))
                    return ActionIds[index];
            // The source surface is inactive in stock menus. Keep the
            // native mouse path available while it owns gameplay controls.
            var location = renderView.ConvertPointFromView(point, this);
            var bounds = renderView.Bounds;
            if (!bounds.Contains(location))
                return null;
            if (sourceOwned && scene == TouchScene.Inventory)
            {
                // The Swift gameplay surface deliberately leaves inventory
                // hit regions to this overlay's existing inventory transport.
                if (!PocketGameBridge.MobileInventoryActive()) return Pointer;
                return PocketGameBridge.HitMobileInventory(
                    (double)((location.X - bounds.X) / bounds.Width),
                    (double)((location.Y - bounds.Y) / bounds.Height)) ? Pointer : null;
            }
            if (sourceOwned && scene != TouchScene.Menu) return null;
            // Keep the hotbar and top-row HUD tappable in Aim only mode.
            return twinStick && Gameplay && (location.Y - bounds.Y < bounds.Height * 0.14 ||
                (CustomControls.IsPocket(inputProfile.Get("ControlStyle")) && PocketGameBridge.HitHotbar(
                    (double)((location.X - bounds.X) / bounds.Width), (double)((location.Y - bounds.Y) / bounds.Height))))
                ? HudPointer : Pointer;
        }

        public override void TouchesMoved(NSSet touches, UIEvent? evt)
        {
            foreach (var touch in touches.ToArray<UITouch>())
            {
                if (!contacts.TryGetValue(touch.Handle, out var contact))
                    continue;
                var point = touch.LocationInView(this);
                if (contact.Target == "Native inventory") SendInventoryContact(touch.Handle,"move",point);
                if (contact.Press is { } press)
                {
                    var frame = SdlInput.FrameSerial();
                    if (press.Move((double)point.X, (double)point.Y, frame))
                        MovePointer(new CGPoint(press.OriginX, press.OriginY));
                    else if (!press.Dragging || press.FollowDrag(frame))
                        MovePointer(point);
                }
                else if (contact.Target is Pointer or HudPointer)
                {
                    if (!HasAim())
                    {
                        var viewport = renderView.Frame.Size;
                        if (contact.Target == Pointer && Gameplay && pointerMode == "Trackpad" &&
                            viewport.Width > 0 && viewport.Height > 0)
                        {
                            SdlInput.MovePointer((float)((point.X - contact.Position.X) / viewport.Width),
                                (float)((point.Y - contact.Position.Y) / viewport.Height), true);
                        }
                        else
                            MovePointer(point);
                    }
                }
                contacts[touch.Handle] = contact with { Position = point };
            }
            UpdateSticks();
            changed();
        }

        public override void TouchesEnded(NSSet touches, UIEvent? evt) => EndTouches(touches, cancelled: false);
        public override void TouchesCancelled(NSSet touches, UIEvent? evt) => EndTouches(touches, cancelled: true);

        private void EndTouches(NSSet touches, bool cancelled)
        {
            foreach (var touch in touches.ToArray<UITouch>())
            {
                if (activeTouches.Remove(touch.Handle))
                    restoreTouchControls();
                if (!contacts.Remove(touch.Handle, out var contact)) continue;
                var point = touch.LocationInView(this);
                if (contact.Target == "Native inventory") { SendInventoryContact(touch.Handle,cancelled ? "cancel" : "up",point);continue; }
                if (cancelled) continue;
                if (contact.Press is { } press)
                {
                    press.Update(Environment.TickCount64);
                    if (press.TapOnRelease || (press.RightClick && !press.RightClickObserved))
                    {
                        MovePointer(point);
                        pendingInventoryTap |= press.TapOnRelease;
                        pendingInventoryRightTap |= press.RightClick;
                    }
                }
                var releasedControl = placements.FirstOrDefault(x => x.Id == contact.Target);
                if (releasedControl?.Action == "QuickPotions" && Widget(contact.Target) is { } radialWidget)
                {
                    var frame = radialWidget.Frame;
                    var choice = ControlAppearance.PotionSelection((double)(point.X - frame.GetMidX()), (double)(point.Y - frame.GetMidY()), (double)Math.Min(frame.Width, frame.Height) / 2);
                    if (choice is >= 1 and <= 3) requestUtility?.Invoke(choice == 1 ? "QuickHeal" : choice == 2 ? "QuickMana" : "QuickBuff");
                }
                if (releasedControl is not null && Widget(contact.Target)?.Frame.Contains(point) == true)
                {
                    if (releasedControl.Action is "ShowKeyboard" or "EditControls" or "Pause") requestUtility?.Invoke(releasedControl.Action);
                    if (releasedControl.Action == "AimMode") { aimAndUse = !aimAndUse; aimMode.Text = aimAndUse ? "Aim + use" : "Aim only"; }
                }
                if (contact.Target == Pause && string.IsNullOrEmpty(releasedControl?.Action) && pause.Frame.Contains(point))
                    requestPause?.Invoke();
                if (contact.Target == AimMode && string.IsNullOrEmpty(releasedControl?.Action) && aimMode.Frame.Contains(point))
                {
                    aimAndUse = !aimAndUse;
                    aimMode.Text = aimAndUse ? "Aim + use" : "Aim only";
                }
            }
            UpdateSticks();
            changed();
        }

        private void SendInventoryContact(nint finger,string phase,CGPoint point) {
            MovePointer(point);
            var p = renderView.ConvertPointFromView(point,this);var bounds = renderView.Bounds;
            if (bounds.Width > 0 && bounds.Height > 0) PocketGameBridge.InventoryPointer(finger.ToString(),phase,(double)((p.X-bounds.X)/bounds.Width),(double)((p.Y-bounds.Y)/bounds.Height));
        }
        public void ClearTouches()
        {
            foreach (var (finger,contact) in contacts) if (contact.Target == "Native inventory") SendInventoryContact(finger,"cancel",contact.Position);
            pendingInventoryTap = false;
            pendingInventoryRightTap = false;
            contacts.Clear();
            UpdateSticks();
        }

        public void ResetActiveTouches() => activeTouches.Clear();

        private int artworkState;
        public void RefreshGameArtwork()
        {
            if(sourceOwned)return;
            var state = PocketGameBridge.StateFlags();
            if (state == artworkState) return;
            artworkState = state; UpdateSticks();
        }

        private void UpdateSticks()
        {
            if (CustomControls.IsPocket(inputProfile.Get("ControlStyle")))
                foreach (var item in placements.Where(x => x.UseArtwork && x.Id != MoveStick && x.Id != AimStick))
                    if (Widget(item.Id) is { } widget)
                    {
                        var contact = contacts.Values.FirstOrDefault(x => x.Target == item.Id);
                        var point = item.Action == "QuickPotions" && contact.Target is not null
                            ? new CGPoint(contact.Position.X - widget.Frame.GetMidX(), contact.Position.Y - widget.Frame.GetMidY()) : CGPoint.Empty;
                        ControlAppearance.UpdateState(widget, point, contact.Target is not null, aimAndUse);
                    }
            movement.SetDirection(Direction(MoveStick, movement), aimAndUse);
            aim.SetDirection(Direction(AimStick, aim), aimAndUse);
        }

        private CGPoint Direction(string target, Stick stick)
        {
            foreach (var contact in contacts.Values)
                if (contact.Target == target)
                    return stick.Direction(contact.Position);
            return CGPoint.Empty;
        }

        private bool HasAim() => ActiveDirection(Direction(AimStick, aim));

        private bool ActiveDirection(CGPoint vector) => vector.X * vector.X + vector.Y * vector.Y >= 0.18 * 0.18;

        private void MovePointer(CGPoint point)
        {
            var location = renderView.ConvertPointFromView(point, this);
            var bounds = renderView.Bounds;
            if (bounds.Width > 0 && bounds.Height > 0)
                SdlInput.MovePointer((float)((location.X - bounds.X) / bounds.Width),
                    (float)((location.Y - bounds.Y) / bounds.Height), false);
        }

        public int CollectBindings(HashSet<int> result, HashSet<int> held)
        {
            var aimVector = Direction(AimStick, aim);
            var aiming = ActiveDirection(aimVector);
            if (aiming)
            {
                var origin = readAimOrigin?.Invoke() ?? (X: 0.5, Y: 0.5);
                var bounds = renderView.Bounds;
                if (bounds.Width > 0 && bounds.Height > 0)
                {
                    // Keep the target within normal pickaxe and placement reach.
                    var distance = Math.Min((double)bounds.Width, (double)bounds.Height) * 0.115;
                    SdlInput.MovePointer((float)(origin.X + aimVector.X * distance / bounds.Width),
                        (float)(origin.Y + aimVector.Y * distance / bounds.Height), false);
                }
                if (aimAndUse)
                {
                    if (customBindings.TryGetValue("Use", out var useChord)) result.UnionWith(useChord);
                    else result.Add(bindings["Use"]);
                }
            }

            if (pendingInventoryTap)
            {
                result.Add(-1);
                pendingInventoryTap = false;
            }
            if (pendingInventoryRightTap)
            {
                result.Add(-3);
                pendingInventoryRightTap = false;
            }
            foreach (var contact in contacts.Values)
            {
                if (contact.Press is { } press)
                {
                    press.Update(Environment.TickCount64);
                    if (press.RightClick)
                    {
                        result.Add(-3); // Actual right mouse button, independent of Interact bindings.
                        press.RightClickObserved = true;
                    }
                    else if (press.Dragging)
                    {
                        if (press.FollowDrag(SdlInput.FrameSerial()))
                            MovePointer(new CGPoint(press.X, press.Y));
                        result.Add(-1);
                    }
                    continue;
                }
                if (!sourceOwned && customBindings.TryGetValue(contact.Target, out var chord))
                {
                    result.UnionWith(chord);
                    continue;
                }
                switch (contact.Target)
                {
                    case MoveStick:
                        var movementVector = movement.Direction(contact.Position);
                        if (Math.Abs((double)movementVector.X) >= 0.25)
                            held.Add(bindings[movementVector.X < 0 ? "Left" : "Right"]);
                        if (Math.Abs((double)movementVector.Y) >= 0.36)
                            held.Add(bindings[movementVector.Y < 0 ? "Up" : "Down"]);
                        break;
                    case HudPointer:
                        if (!aiming)
                            result.Add(-1);
                        break;
                    case Pointer:
                        if (!Gameplay || (!aiming && pointerMode == "Tap and drag"))
                            result.Add(-1);
                        break;
                    case AimStick:
                    case AimMode:
                    case Pause:
                        break;
                    default:
                        if (bindings.TryGetValue(contact.Target, out var binding)) result.Add(binding);
                        break;
                }
            }
            result.UnionWith(held);
            result.Remove(0);
            // Terraria can keep the original facing for the duration of a
            // swing even as the cursor crosses to the other side.
            return aiming && aimAndUse && Math.Abs((double)aimVector.X) >= 0.18
                ? Math.Sign((double)aimVector.X) : 0;
        }

        private sealed class Stick : UIView
        {
            public ControlPlacement? ControlStyle { get; set; }
            private readonly UIView thumb;
            private readonly UILabel caption;
            private CGPoint direction;
            private bool aimAndUse = true;

            public Stick(string text)
            {
                UserInteractionEnabled = false;
                BackgroundColor = UIColor.FromRGBA(0.07f, 0.09f, 0.13f, 0.48f);
                Layer.BorderColor = UIColor.White.ColorWithAlpha(0.42f).CGColor;
                Layer.BorderWidth = 1;
                thumb = Badge("");
                thumb.BackgroundColor = UIColor.White.ColorWithAlpha(0.3f);
                AddSubview(thumb);
                caption = new UILabel
                {
                    Text = text, TextColor = UIColor.White, TextAlignment = UITextAlignment.Center,
                    Font = UIFont.SystemFontOfSize(11, UIFontWeight.Semibold), UserInteractionEnabled = false
                };
                AddSubview(caption);
            }

            public bool Contains(CGPoint point)
            {
                var x = point.X - Frame.GetMidX();
                var y = point.Y - Frame.GetMidY();
                return ControlStyle?.UseArtwork != true && Layer.CornerRadius < Math.Min(Frame.Width, Frame.Height) / 2
                    ? Frame.Contains(point) : x * x / Math.Max(1, Frame.Width * Frame.Width / 4) + y * y / Math.Max(1, Frame.Height * Frame.Height / 4) <= 1;
            }

            public CGPoint Direction(CGPoint point)
            {
                var x = (double)(point.X - Frame.GetMidX());
                var y = (double)(point.Y - Frame.GetMidY());
                var reach = Math.Max(1, Math.Max((double)Frame.Width * 0.36, Math.Sqrt(x * x + y * y)));
                return new CGPoint(x / reach, y / reach);
            }

            public void SetDirection(CGPoint value, bool use)
            {
                if (direction == value && aimAndUse == use)
                    return;
                direction = value; aimAndUse = use;
                PositionThumb();
            }

            public override void LayoutSubviews()
            {
                base.LayoutSubviews();
                if (ControlStyle is not null) ControlAppearance.Apply(this, ControlStyle);
                else Layer.CornerRadius = Bounds.Width / 2;
                thumb.Hidden = caption.Hidden = ControlStyle?.UseArtwork == true;
                caption.Frame = new CGRect(0, Bounds.Height * 0.69, Bounds.Width, Bounds.Height * 0.25);
                PositionThumb();
            }

            private void PositionThumb()
            {
                if (ControlStyle?.UseArtwork == true) ControlAppearance.UpdateState(this, direction, direction != CGPoint.Empty, aimAndUse);
                var diameter = Bounds.Width * 0.37f;
                var travel = (Bounds.Width - diameter) * 0.46f;
                thumb.Frame = new CGRect(Bounds.GetMidX() - diameter / 2 + direction.X * travel,
                    Bounds.GetMidY() - diameter / 2 + direction.Y * travel, diameter, diameter);
                thumb.Layer.CornerRadius = diameter / 2;
            }
        }
    }
}
