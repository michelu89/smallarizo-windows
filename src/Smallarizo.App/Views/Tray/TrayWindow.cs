using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Smallarizo.Core;
using Smallarizo.Shell;
using Windows.System;

namespace Smallarizo.App;

public sealed partial class TrayWindow
{
    const double Width = 340;

    readonly AppState state;
    readonly Window window;
    readonly AppWindow appWindow;
    readonly StackPanel content = new() { Spacing = 12, Width = Width - 32 };
    readonly Grid root;
    readonly PanelView results;
    readonly Action openSettings;
    readonly Action quit;
    bool historyExpanded;
    bool visible;
    DateTime hiddenAt = DateTime.MinValue;
    bool quitting;
    Rect? lastIcon;

    public TrayWindow(AppState state, Action openSettings, Action quit)
    {
        this.state = state;
        this.openSettings = openSettings;
        this.quit = quit;
        results = new PanelView(state, true);
        root = new Grid { Padding = new Thickness(16), Children = { content } };
        root.KeyDown += OnKeyDown;
        window = new Window { Content = root, Title = "Smallarizo", SystemBackdrop = new DesktopAcrylicBackdrop() };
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
        WindowHandle = Microsoft.UI.Win32Interop.GetWindowFromWindowId(appWindow.Id);
        results.ShareOwner = () => WindowHandle;
        ShellActions.RemoveFrame(WindowHandle);
        ShellActions.MakeToolWindow(WindowHandle, true, false);
        ShellActions.RoundCorners(WindowHandle);
        window.Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated && visible) Hide();
        };
        appWindow.Closing += (_, e) =>
        {
            if (quitting) return;
            e.Cancel = true;
            Hide();
        };
        state.Changed += () =>
        {
            if (visible) Rebuild();
        };
    }

    public nint WindowHandle { get; }

    public bool IsVisible => visible;

    public void Toggle(Rect? iconRect)
    {
        if (visible)
        {
            Hide();
            return;
        }
        if (DateTime.UtcNow - hiddenAt < TimeSpan.FromMilliseconds(250)) return;
        Show(iconRect);
    }

    public void Show(Rect? iconRect)
    {
        state.ReloadHistory();
        Rebuild();
        visible = true;
        Place(iconRect);
        ShellActions.ShowWithoutActivating(WindowHandle, true);
        ShellActions.Activate(WindowHandle);
        window.Activate();
    }

    public void Hide()
    {
        if (!visible) return;
        visible = false;
        hiddenAt = DateTime.UtcNow;
        ShellActions.Hide(WindowHandle);
    }

    void CloseThen(Action action)
    {
        Log.Write("menu action");
        Hide();
        App.Dispatcher!.RunAfter(TimeSpan.FromMilliseconds(150), action);
    }

    void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            Hide();
            e.Handled = true;
        }
    }

    void Place(Rect? iconRect)
    {
        lastIcon = iconRect ?? lastIcon;
        var (cx, cy) = Screens.Cursor();
        var anchorX = lastIcon?.MidX ?? cx;
        var anchorY = lastIcon?.MidY ?? cy;
        var screens = Screens.All();
        var screen = screens.FirstOrDefault(s => s.Bounds.Contains(anchorX, anchorY));
        if (screen.Bounds.Width <= 0) screen = screens.FirstOrDefault(s => s.IsPrimary);
        var scale = screen.Scale;
        root.Measure(new Windows.Foundation.Size(Width, double.PositiveInfinity));
        var width = Math.Ceiling(Width * scale);
        var height = Math.Ceiling(root.DesiredSize.Height * scale);
        var area = screen.WorkArea;
        var gap = 12 * scale;
        height = Math.Min(height, area.Height - 2 * gap);
        double x = Math.Clamp(anchorX - width / 2, area.Left + gap, area.Right - width - gap);
        double y;
        if (area.Bottom < screen.Bounds.Bottom) y = area.Bottom - height - gap;
        else if (area.Top > screen.Bounds.Top) y = area.Top + gap;
        else y = Math.Clamp(anchorY - height - gap, area.Top + gap, area.Bottom - height - gap);
        if (area.Right < screen.Bounds.Right) x = area.Right - width - gap;
        else if (area.Left > screen.Bounds.Left) x = area.Left + gap;
        ShellActions.MoveWindow(WindowHandle, (int)x, (int)y, (int)width, (int)height);
    }

    void Rebuild()
    {
        content.Children.Clear();
        var title = Ui.Text("Smallarizo", 15, FontWeights.SemiBold, null, false);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        content.Children.Add(title);
        content.Children.Add(PickButtons.Row(() => CloseThen(state.ChooseFilesThenGoal), () => CloseThen(state.ChooseFoldersThenGoal)));
        if (state.Items.Count == 0) content.Children.Add(Ui.Caption(L.T("Or simply drag images and PDFs to the handle at the screen edge.")));
        else content.Children.Add(results.Results());
        content.Children.Add(History());
        content.Children.Add(new Border { Height = 1, Background = Ui.CardStroke });
        var settings = Ui.Link(L.T("Settings…"), () => CloseThen(openSettings), 13);
        var saved = Ui.Text(state.Settings.LifetimeSavedBytes > 0 ? L.T("{0} saved", Formatting.Bytes(state.Settings.LifetimeSavedBytes)) : "", 12, null, Ui.Tertiary, false);
        saved.HorizontalAlignment = HorizontalAlignment.Center;
        saved.VerticalAlignment = VerticalAlignment.Center;
        if (state.Settings.LifetimeSavedBytes > 0) ToolTipService.SetToolTip(saved, L.T("This is how much space Smallarizo has saved you so far."));
        var quitLink = Ui.Link(L.T("Quit"), quit, 13);
        content.Children.Add(Ui.Columns((settings, Ui.Auto), (saved, Ui.Star), (quitLink, Ui.Auto)));
        if (visible) Place(null);
    }

    public void Close()
    {
        quitting = true;
        window.Close();
    }
}
