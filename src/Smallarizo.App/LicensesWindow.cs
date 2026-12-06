using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Smallarizo.Shell;

namespace Smallarizo.App;

public sealed class LicensesWindow
{
    readonly Window window;
    readonly List<LicenseEntry> entries = LicenseEntry.LoadAll();
    readonly ListView list = new() { SelectionMode = ListViewSelectionMode.Single };
    readonly ScrollViewer detail = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(24) };
    readonly TextBox search = new() { PlaceholderText = L.T("Search"), Margin = new Thickness(12, 12, 12, 8) };
    List<LicenseEntry> filtered = [];
    bool quitting;

    public LicensesWindow()
    {
        AutomationProperties.SetName(search, L.T("Search"));
        search.TextChanged += (_, _) => Filter();
        list.SelectionChanged += (_, _) => ShowDetail(list.SelectedIndex >= 0 && list.SelectedIndex < filtered.Count ? filtered[list.SelectedIndex] : null);
        var side = new Grid { Width = 250, Background = Ui.Brush("LayerFillColorDefaultBrush") };
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(list, 1);
        side.Children.Add(search);
        side.Children.Add(list);
        var layout = new Grid();
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(detail, 1);
        layout.Children.Add(side);
        layout.Children.Add(detail);
        window = new Window { Content = layout, Title = L.T("Open-source licences"), SystemBackdrop = new MicaBackdrop() };
        window.AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Smallarizo.ico"));
        window.AppWindow.Closing += (_, e) =>
        {
            if (quitting) return;
            e.Cancel = true;
            window.AppWindow.Hide();
        };
        Filter();
    }

    public FrameworkElement TakeContent()
    {
        var content = (FrameworkElement)window.Content;
        window.Content = null;
        return content;
    }

    public void Show()
    {
        var handle = Microsoft.UI.Win32Interop.GetWindowFromWindowId(window.AppWindow.Id);
        var scale = ShellActions.ScaleFor(handle);
        window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)(820 * scale), (int)(580 * scale)));
        window.Activate();
        ShellActions.Activate(handle);
    }

    void Filter()
    {
        var term = search.Text.Trim();
        filtered = term.Length == 0
            ? entries
            : entries.Where(e => e.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase) || e.License.Contains(term, StringComparison.CurrentCultureIgnoreCase)).ToList();
        list.Items.Clear();
        foreach (var entry in filtered)
        {
            var row = Ui.Stack(2, Orientation.Vertical, Ui.Text(entry.Name, 14, null, null, false, 1), Ui.Caption(entry.License));
            row.Padding = new Thickness(0, 4, 0, 4);
            AutomationProperties.SetName(row, entry.Name + ", " + entry.License);
            list.Items.Add(row);
        }
        if (entries.Count == 0)
        {
            detail.Content = Ui.Text(L.T("No third-party libraries"), 16);
            return;
        }
        if (filtered.Count > 0) list.SelectedIndex = 0;
        else detail.Content = Ui.Text(L.T("No results for “{0}”", term), 14, null, Ui.Secondary);
    }

    void ShowDetail(LicenseEntry? entry)
    {
        if (entry == null)
        {
            detail.Content = Ui.Text(L.T("Select a component"), 14, null, Ui.Secondary);
            return;
        }
        var stack = Ui.Stack(0);
        var name = Ui.Text(entry.Name, 22, FontWeights.SemiBold);
        AutomationProperties.SetHeadingLevel(name, AutomationHeadingLevel.Level1);
        stack.Children.Add(name);
        var badge = new Border { Padding = new Thickness(8, 2, 8, 3), CornerRadius = new CornerRadius(10), Background = Ui.SubtleFill, Child = Ui.Text(entry.License, 12, FontWeights.Medium, null, false) };
        var version = Ui.Text(entry.Version, 13, null, Ui.Secondary, false);
        version.VerticalAlignment = VerticalAlignment.Center;
        var meta = Ui.Stack(8, Orientation.Horizontal, version, badge);
        meta.Margin = new Thickness(0, 8, 0, 0);
        stack.Children.Add(meta);
        var copyright = Ui.Stack(3);
        copyright.Margin = new Thickness(0, 8, 0, 16);
        foreach (var line in entry.Copyright) copyright.Children.Add(SelectableText(line, 13, null));
        stack.Children.Add(copyright);
        foreach (var section in entry.Sections)
        {
            stack.Children.Add(new Border { Height = 1, Background = Ui.CardStroke });
            var title = Ui.Text(section.Title, 13, FontWeights.SemiBold, Ui.Secondary);
            title.Margin = new Thickness(0, 16, 0, 8);
            AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
            stack.Children.Add(title);
            var text = SelectableText(section.Text, 11, new FontFamily("Cascadia Mono,Consolas"));
            text.Margin = new Thickness(0, 0, 0, 16);
            stack.Children.Add(text);
        }
        detail.Content = stack;
        detail.ChangeView(null, 0, null, true);
    }

    static TextBlock SelectableText(string text, double size, FontFamily? font)
    {
        var block = Ui.Text(text, size, null, Ui.Secondary);
        block.IsTextSelectionEnabled = true;
        if (font != null) block.FontFamily = font;
        return block;
    }

    public void Close()
    {
        quitting = true;
        window.Close();
    }
}
