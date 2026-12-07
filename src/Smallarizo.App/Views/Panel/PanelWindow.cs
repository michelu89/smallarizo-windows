using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Smallarizo.Core;
using Smallarizo.Shell;
using VirtualKey = Windows.System.VirtualKey;

namespace Smallarizo.App;

public sealed partial class PanelWindow : IPanelHost
{
    const double ScreenGap = 12;
    static readonly TimeSpan SlideDuration = TimeSpan.FromMilliseconds(260);
    static readonly TimeSpan DragEndGrace = TimeSpan.FromMilliseconds(450);

    readonly AppState state;
    readonly Window window;
    readonly AppWindow appWindow;
    readonly PanelView view;
    readonly Grid root;
    readonly EdgeHandle handle;
    readonly DispatcherQueue dispatcher;
    readonly DispatcherQueueTimer animationTimer;
    readonly DispatcherQueueTimer dragTimer;
    readonly DispatcherQueueTimer idleTimer;
    readonly DispatcherQueueTimer fullscreenTimer;
    ScreenInfo? activeScreen;
    bool shown;
    bool quitting;
    bool isPinnedOpen;
    bool dragOutActive;
    bool handleSuppressedByFullscreen;
    readonly PanelPresence presence = new();
    Rect? currentFrame;
    Animation? animation;

    sealed record Animation(Rect From, Rect To, DateTime Start, bool Hiding, bool Fade);

    public PanelWindow(AppState state, DispatcherQueue dispatcher)
    {
        this.state = state;
        this.dispatcher = dispatcher;
        view = new PanelView(state);
        root = new Grid { Padding = new Thickness(12), Children = { view.Element } };
        root.PreviewKeyDown += OnKeyDown;
        window = new Window
        {
            Content = root,
            Title = "Smallarizo",
            SystemBackdrop = new DesktopAcrylicBackdrop(),
        };
        appWindow = window.AppWindow;
        appWindow.IsShownInSwitchers = false;
        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }
        appWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Smallarizo.ico"));
        WindowHandle = Microsoft.UI.Win32Interop.GetWindowFromWindowId(appWindow.Id);
        ShellActions.RemoveFrame(WindowHandle);
        ShellActions.MakeToolWindow(WindowHandle, true, false);
        ShellActions.RoundCorners(WindowHandle);
        appWindow.Closing += (_, e) =>
        {
            if (quitting) return;
            e.Cancel = true;
            state.HidePanel();
        };

        handle = new EdgeHandle(L.T("Smallarizo – open or close the drop area"), L.T("Smallarizo: drag images or PDFs here · Click: open or close"));
        handle.Clicked += ToggleFromHandle;
        handle.DragEnteredHandler = HandleDragEntered;
        handle.DroppedHandler = HandleDropped;

        animationTimer = dispatcher.Repeating(TimeSpan.FromMilliseconds(8), StepAnimation);
        dragTimer = dispatcher.Repeating(TimeSpan.FromMilliseconds(50), PollDrag);
        idleTimer = dispatcher.Repeating(TimeSpan.FromSeconds(2), IdleTick);
        fullscreenTimer = dispatcher.Repeating(TimeSpan.FromMilliseconds(1500), CheckFullscreen);
        fullscreenTimer.Start();

        state.Changed += OnStateChanged;
        state.HoverChanged += view.RefreshHover;
        state.RejectionChanged += rejecting => handle.Rejecting = rejecting;
        state.Settings.Changed += key =>
        {
            if (key is nameof(AppSettings.PanelPosition) or nameof(AppSettings.ShowsEdgeHandle) or nameof(AppSettings.ScreenMode)) LayoutChanged();
        };
        view.DropTargetsRebuilt += () => dispatcher.TryEnqueue(Fit);
        state.PanelHost = this;
        ApplyTheme();
        LayoutChanged();
    }

    public nint WindowHandle { get; }

    public EdgeHandle Handle => handle;

    public bool IsShown => shown;

    public void ApplyTheme()
    {
        var settings = new Windows.UI.ViewManagement.UISettings();
        var background = settings.GetColorValue(Windows.UI.ViewManagement.UIColorType.Background);
        var dark = background.R + background.G + background.B < 384;
        var highContrast = new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast;
        handle.Configure(dark, highContrast ? SystemAccent(settings) : BrandColors.Argb(dark));
    }

    static uint SystemAccent(Windows.UI.ViewManagement.UISettings settings)
    {
        var accent = settings.GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);
        return (uint)(accent.A << 24 | accent.R << 16 | accent.G << 8 | accent.B);
    }

    void OnStateChanged()
    {
        view.Refresh();
        view.ForgetPasswordBoxes();
        if (shown && animation == null) Fit();
    }

    void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var control = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (view.HandleKey(e.Key, control)) e.Handled = true;
    }

    ScreenInfo Screen()
    {
        if (activeScreen is ScreenInfo screen && Screens.Matching(screen.Bounds) is ScreenInfo fresh) return fresh;
        var all = Screens.All();
        return all.FirstOrDefault(s => s.IsPrimary) is { Bounds.Width: > 0 } primary ? primary : all.FirstOrDefault();
    }

    public void LayoutChanged()
    {
        if (activeScreen is ScreenInfo current && Screens.Matching(current.Bounds) == null) activeScreen = null;
        if (state.Settings.ScreenMode == PanelScreenMode.Main) activeScreen = Screens.All().FirstOrDefault(s => s.IsPrimary);
        UpdateHandle();
        if (shown && animation == null) Fit();
    }

    void UpdateHandle()
    {
        if (handleSuppressedByFullscreen && !shown)
        {
            handle.Hide();
            return;
        }
        handle.Place(state.Settings.PanelPosition, Screen(), state.Settings.ShowsEdgeHandle);
        handle.Show();
    }

    void CheckFullscreen()
    {
        var fullscreen = !shown && Screens.ForegroundIsFullscreen(Screen());
        if (fullscreen == handleSuppressedByFullscreen) return;
        handleSuppressedByFullscreen = fullscreen;
        UpdateHandle();
    }

    Rect TargetFrame()
    {
        var screen = Screen();
        var scale = screen.Scale;
        root.Measure(new Windows.Foundation.Size(PanelView.ContentWidth + 24, double.PositiveInfinity));
        var size = root.DesiredSize;
        var gap = ScreenGap * scale;
        var area = screen.WorkArea.Inflate(-gap, -gap);
        var width = Math.Ceiling((PanelView.ContentWidth + 24) * scale);
        var height = Math.Ceiling(Math.Max(size.Height, 60) * scale);
        return PanelPlacement.ContentFrame(width, height, state.Settings.PanelPosition, area).Integral();
    }

    void Fit()
    {
        if (!shown) return;
        var frame = TargetFrame();
        if (currentFrame == frame) return;
        Move(frame);
    }

    void Move(Rect frame)
    {
        currentFrame = frame;
        ShellActions.MoveWindow(WindowHandle, (int)frame.X, (int)frame.Y, (int)frame.Width, (int)frame.Height);
    }

    public void PrepareForShow()
    {
        if (shown) return;
        activeScreen = Screens.Choose(state.Settings.ScreenMode) ?? activeScreen;
        view.Refresh();
        UpdateHandle();
    }

    public void Sync(bool visible, bool wasVisible)
    {
        if (visible)
        {
            if (!shown || animation?.Hiding == true) SlideIn();
            if (state.Settings.ShowsEdgeHandle || !handleSuppressedByFullscreen) handle.BringToFront();
            return;
        }
        if (!wasVisible) return;
        isPinnedOpen = false;
        idleTimer.Stop();
        SlideOut();
    }

    void ToggleFromHandle()
    {
        state.HotKey();
        isPinnedOpen = state.IsPanelPresented;
        if (!isPinnedOpen) return;
        idleTimer.Stop();
        ActivateSoon();
    }

    public void ToggleAtCursor() => state.HotKey();

    public void ActivateSoon()
    {
        dispatcher.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (!shown) return;
            ShellActions.Activate(WindowHandle);
            root.Focus(FocusState.Programmatic);
        });
    }

    public void ResultShown(TimeSpan timeout)
    {
        idleTimer.Stop();
        presence.ResultShown(timeout, isPinnedOpen);
        if (presence.IsCounting) idleTimer.Start();
    }

    void IdleTick()
    {
        if (!state.IsPanelPresented)
        {
            idleTimer.Stop();
            return;
        }
        var (x, y) = Screens.Cursor();
        var inUse = currentFrame is Rect frame && frame.Contains(x, y) || state.IsProcessing || ShellActions.IsForeground(WindowHandle);
        if (!presence.Tick(idleTimer.Interval, inUse)) return;
        idleTimer.Stop();
        Log.Write("idle timeout");
        state.IdleElapsed();
    }

    public void Announce(string message) => view.Announce(message);

    public void Close()
    {
        animationTimer.Stop();
        dragTimer.Stop();
        idleTimer.Stop();
        fullscreenTimer.Stop();
        handle.Dispose();
        quitting = true;
        window.Close();
    }
}
