using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Smallarizo.Shell;

namespace Smallarizo.App;

public sealed partial class SettingsWindow
{
    readonly AppState state;
    readonly Window window;
    readonly ScrollViewer scroller = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(24, 8, 24, 24) };
    readonly SelectorBar tabs = new();
    readonly Action quit;
    int tab;
    int? removedCount;
    string? launchError;
    bool open;
    LicensesWindow? licenses;
    string signature = "";
    bool quitting;
    string? pendingRecipient;

    public SettingsWindow(AppState state, Action quit)
    {
        this.state = state;
        this.quit = quit;
        foreach (var (title, glyph) in new[] { (L.T("General"), ""), (L.T("Saving"), ""), (L.T("About"), "") })
        {
            tabs.Items.Add(new SelectorBarItem { Text = title, Icon = new FontIcon { Glyph = glyph } });
        }
        tabs.SelectedItem = tabs.Items[0];
        tabs.SelectionChanged += (_, _) =>
        {
            tab = tabs.Items.IndexOf(tabs.SelectedItem);
            Rebuild();
        };
        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        tabs.Margin = new Thickness(16, 8, 16, 0);
        Grid.SetRow(scroller, 1);
        layout.Children.Add(tabs);
        layout.Children.Add(scroller);
        window = new Window { Content = layout, Title = L.T("Settings…").TrimEnd('…', '.') + " – Smallarizo", SystemBackdrop = new MicaBackdrop() };
        window.AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Smallarizo.ico"));
        window.AppWindow.Closing += (_, e) =>
        {
            if (quitting) return;
            e.Cancel = true;
            open = false;
            window.AppWindow.Hide();
        };
        state.Changed += RebuildIfNeeded;
        state.Settings.Changed += () => App.Dispatcher?.TryEnqueue(RebuildIfNeeded);
    }

    string Signature()
    {
        var s = state.Settings;
        return $"{s.AutoScreenshots}|{state.ScreenshotWatcher?.Folder}|{s.SaveMode}|{s.OutputFolder}|{s.OutputPreference}|{s.ScreenMode}|{s.NeedsRestartForLanguage}|{s.PanelPosition}|{launchError}|{removedCount}";
    }

    void RebuildIfNeeded()
    {
        if (!open || Signature() == signature) return;
        Rebuild();
    }

    public nint WindowHandle => Microsoft.UI.Win32Interop.GetWindowFromWindowId(window.AppWindow.Id);

    public void Show()
    {
        open = true;
        Rebuild();
        var scale = ShellActions.ScaleFor(WindowHandle);
        var area = DisplayArea.GetFromWindowId(window.AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = (int)(600 * scale);
        var height = (int)Math.Min(720 * scale, area.Height - 40);
        window.AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
        window.Activate();
        ShellActions.Activate(WindowHandle);
    }

    public FrameworkElement Page(int index) => index switch
    {
        0 => General(),
        1 => Saving(),
        _ => About(),
    };

    void Rebuild()
    {
        signature = Signature();
        var offset = scroller.VerticalOffset;
        scroller.Content = Page(tab);
        scroller.UpdateLayout();
        scroller.ChangeView(null, offset, null, true);
    }

    public void CommitPending()
    {
        if (pendingRecipient != null) state.Settings.MailRecipient = pendingRecipient;
    }

    public void Close()
    {
        CommitPending();
        quitting = true;
        licenses?.Close();
        window.Close();
    }
}
