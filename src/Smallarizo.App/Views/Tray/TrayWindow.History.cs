using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Smallarizo.Core;
using Smallarizo.Storage;

namespace Smallarizo.App;

public sealed partial class TrayWindow
{
    FrameworkElement History()
    {
        var entries = state.History;
        var body = Ui.Stack(4);
        if (entries.Count == 0)
        {
            body.Children.Add(Ui.Caption(L.T("Nothing compressed yet. Results from the last 24 hours appear here.")));
        }
        else
        {
            var list = Ui.Stack(4);
            foreach (var entry in entries) list.Children.Add(HistoryRow(entry));
            body.Children.Add(new ScrollViewer { Content = list, MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            body.Children.Add(Ui.Link(L.T("Clear history"), state.ClearHistory, 12));
        }
        var expander = new Expander
        {
            Header = Ui.Stack(8, Orientation.Horizontal, Ui.Icon("", 14), Ui.Text(L.T("History (24 hours)"), 13, null, null, false)),
            Content = body,
            IsExpanded = historyExpanded,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        expander.Expanding += (_, _) =>
        {
            historyExpanded = true;
            App.Dispatcher?.TryEnqueue(() => Place(null));
        };
        expander.Collapsed += (_, _) =>
        {
            historyExpanded = false;
            App.Dispatcher?.TryEnqueue(() => Place(null));
        };
        return expander;
    }

    FrameworkElement HistoryRow(HistoryEntry entry)
    {
        var image = new Image { Width = 28, Height = 28, Stretch = Microsoft.UI.Xaml.Media.Stretch.UniformToFill };
        var thumb = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(6), Background = Ui.SubtleFill, Child = image };
        _ = LoadThumb(image, entry.OutputPath);
        var name = Ui.Text(entry.SourceName, 12, null, null, false, 1);
        var sizes = Ui.Small($"{Formatting.Bytes(entry.OriginalBytes)} → {Formatting.Bytes(entry.OutputBytes)}");
        var when = Ui.Small(Relative(entry.Date), Ui.Tertiary);
        when.VerticalAlignment = VerticalAlignment.Center;
        var row = Ui.Columns((thumb, Ui.Auto), (Ui.Stack(0, Orientation.Vertical, name, sizes), Ui.Star), (when, Ui.Auto));
        row.Padding = new Thickness(4);
        row.Background = Ui.Solid(Microsoft.UI.Colors.Transparent);
        DragOut.Enable(row, () => new[] { entry.OutputPath });
        AutomationProperties.SetName(row, entry.SourceName);
        AutomationProperties.SetHelpText(row, L.T("Drag into another app to share."));
        return row;
    }

    static async Task LoadThumb(Image image, string path)
    {
        var kind = ImageKindExtensions.FromPath(path);
        if (kind == null) return;
        var source = await Thumbnails.Load(path, kind.Value, 64);
        if (source != null) image.Source = source;
    }

    static string Relative(DateTimeOffset date)
    {
        var span = DateTimeOffset.Now - date;
        if (span.TotalMinutes < 1) return L.T("just now");
        if (span.TotalHours < 1) return L.Plural((long)span.TotalMinutes, "{0} min. ago", (long)span.TotalMinutes);
        return L.Plural((long)span.TotalHours, "{0} hr. ago", (long)span.TotalHours);
    }
}
