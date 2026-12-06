using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Smallarizo.Shell;

namespace Smallarizo.App;

public static class SettingsControls
{
    public static TextBlock Header(string text)
    {
        var header = Ui.Text(text, 14, FontWeights.SemiBold);
        header.Margin = new Thickness(0, 16, 0, 0);
        AutomationProperties.SetHeadingLevel(header, AutomationHeadingLevel.Level2);
        return header;
    }

    public static FrameworkElement Section(params UIElement[] rows)
    {
        var stack = Ui.Stack(10);
        foreach (var row in rows) stack.Children.Add(row);
        return Ui.Card(stack, 16);
    }

    public static FrameworkElement Labeled(string label, UIElement control)
    {
        var text = Ui.Text(label, 14);
        text.VerticalAlignment = VerticalAlignment.Center;
        if (control is FrameworkElement element)
        {
            element.HorizontalAlignment = HorizontalAlignment.Right;
            AutomationProperties.SetName(element, label);
        }
        return Ui.Columns((text, Ui.Star), (control, Ui.Auto));
    }

    public static ToggleSwitch Toggle(string label, bool value, Action<bool> changed)
    {
        var toggle = new ToggleSwitch { Header = null, IsOn = value, OnContent = "", OffContent = "", MinWidth = 0 };
        AutomationProperties.SetName(toggle, label);
        toggle.Toggled += (_, _) => changed(toggle.IsOn);
        return toggle;
    }

    public static ComboBox Choice<T>(List<(T Value, string Title)> options, T selected, Action<T> changed)
    {
        var box = new ComboBox { MinWidth = 200 };
        foreach (var option in options) box.Items.Add(option.Title);
        box.SelectedIndex = Math.Max(0, options.FindIndex(o => EqualityComparer<T>.Default.Equals(o.Value, selected)));
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0) changed(options[box.SelectedIndex].Value);
        };
        return box;
    }

    public static FrameworkElement FolderRow(string label, string folder)
    {
        var title = Ui.Text(label, 14);
        title.VerticalAlignment = VerticalAlignment.Center;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var display = folder.StartsWith(home, StringComparison.OrdinalIgnoreCase) ? "~" + folder[home.Length..] : folder;
        var path = Ui.Caption(display);
        path.TextWrapping = TextWrapping.NoWrap;
        path.VerticalAlignment = VerticalAlignment.Center;
        path.IsTextSelectionEnabled = true;
        ToolTipService.SetToolTip(path, folder);
        var reveal = new Button { Content = L.T("Show in Explorer"), FontSize = 12 };
        reveal.Click += (_, _) =>
        {
            Directory.CreateDirectory(folder);
            ShellActions.Open(folder);
        };
        return Ui.Columns((title, Ui.Auto), (path, Ui.Star), (reveal, Ui.Auto));
    }
}
