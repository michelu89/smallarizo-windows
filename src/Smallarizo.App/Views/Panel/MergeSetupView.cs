using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Smallarizo.Core;

namespace Smallarizo.App;

public sealed class MergeSetupView(AppState state, Func<FrameworkElement> sizePicker)
{
    public FrameworkElement Build()
    {
        var items = state.MergeItems;
        var stack = Ui.Stack(10);
        stack.Children.Add(Ui.Caption(L.T("Page order – drag or use the arrows to change it.")));
        var list = new ListView
        {
            SelectionMode = ListViewSelectionMode.None,
            CanReorderItems = true,
            CanDragItems = true,
            AllowDrop = true,
            MaxHeight = 6 * 46,
            Padding = new Thickness(0),
        };
        for (var index = 0; index < items.Count; index++) list.Items.Add(MergeRow(items[index], index + 1, items.Count));
        list.DragItemsCompleted += (_, _) =>
        {
            var order = list.Items.OfType<FrameworkElement>().Select(e => e.Tag).OfType<Guid>().ToList();
            for (var i = 0; i < order.Count; i++) state.MoveMergeItemTo(order[i], i);
        };
        stack.Children.Add(list);

        var automatic = new ToggleButton { Content = L.T("Automatic"), IsChecked = !state.MergeFitsSize, HorizontalAlignment = HorizontalAlignment.Stretch };
        var fit = new ToggleButton { Content = L.T("Fit to size"), IsChecked = state.MergeFitsSize, HorizontalAlignment = HorizontalAlignment.Stretch };
        automatic.Click += (_, _) => { state.MergeFitsSize = false; state.Notify(); };
        fit.Click += (_, _) => { state.MergeFitsSize = true; state.Notify(); };
        var mode = Ui.EqualColumns(4, automatic, fit);
        AutomationProperties.SetName(mode, L.T("Size"));
        var sizing = Ui.Stack(6, Orientation.Vertical, mode);
        if (state.MergeFitsSize) sizing.Children.Add(sizePicker());
        stack.Children.Add(sizing);

        var warnings = state.MergeWarnings;
        var notes = Ui.Stack(4, Orientation.Vertical, Ui.Caption(L.T("The originals are combined and then compressed once.")));
        if (warnings.Signed > 0) notes.Children.Add(Ui.Caption(L.T("Signed PDFs: the digital signature is no longer valid in the new PDF."), Ui.Caution));
        if (warnings.Encrypted > 0) notes.Children.Add(Ui.Caption(L.T("Password-protected PDFs: the new PDF has no password.")));
        if (warnings.Animated > 0) notes.Children.Add(Ui.Caption(L.T("Animated images: only the first frame goes into the PDF.")));
        stack.Children.Add(notes);

        var cancel = new Button { Content = L.T("Cancel"), MinHeight = 34 };
        cancel.Click += (_, _) => state.CancelMerge();
        var createContent = Ui.Stack(6, Orientation.Horizontal);
        if (state.IsMerging) createContent.Children.Add(new ProgressRing { Width = 14, Height = 14, IsIndeterminate = true });
        createContent.Children.Add(new TextBlock { Text = L.T("Create PDF") });
        var create = new Button { Content = createContent, IsEnabled = !state.IsMerging && items.Count >= 2, MinHeight = 34 };
        Ui.MakeAccent(create);
        create.Click += (_, _) => state.CreateMergedPdf();
        AutomationProperties.SetName(create, L.T("Create PDF"));
        stack.Children.Add(Ui.Columns((cancel, Ui.Auto), (new Grid(), Ui.Star), (create, Ui.Auto)));
        return stack;
    }

    FrameworkElement MergeRow(FileItem item, int position, int count)
    {
        var number = Ui.Text(position.ToString(Formatting.Culture), 12, FontWeights.SemiBold, Ui.Secondary, false);
        number.Width = 16;
        number.VerticalAlignment = VerticalAlignment.Center;
        var thumb = Ui.Square(state.Thumbnail(item), 30, 6);
        var name = Ui.Text(item.Name, 13, null, null, false, 1);
        var kind = Ui.Text(item.Result?.SourceKind == ImageKind.Pdf ? L.T("PDF – pages stay as they are") : L.T("Image – becomes one page"), 11, null, Ui.Secondary, false, 1);
        var text = Ui.Stack(1, Orientation.Vertical, name, kind);
        text.VerticalAlignment = VerticalAlignment.Center;
        var up = ArrowButton("", L.T("Move up"), position > 1, () => state.MoveMergeItem(item.Id, -1));
        var down = ArrowButton("", L.T("Move down"), position < count, () => state.MoveMergeItem(item.Id, 1));
        var row = Ui.Columns((number, Ui.Auto), (thumb, Ui.Auto), (text, Ui.Star), (up, Ui.Auto), (down, Ui.Auto));
        row.Height = 40;
        row.Padding = new Thickness(8, 0, 4, 0);
        row.CornerRadius = new CornerRadius(8);
        row.Background = Ui.CardFill;
        row.BorderBrush = Ui.CardStroke;
        row.BorderThickness = new Thickness(1);
        row.Margin = new Thickness(0, 3, 0, 3);
        row.Tag = item.Id;
        AutomationProperties.SetName(row, L.T("{0}. {1}", position, item.Name));
        return row;
    }

    static Button ArrowButton(string glyph, string name, bool enabled, Action click)
    {
        var button = new Button
        {
            Content = Ui.Icon(glyph, 12),
            Padding = new Thickness(6),
            MinWidth = 0,
            MinHeight = 0,
            Background = Ui.Solid(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            IsEnabled = enabled,
            VerticalAlignment = VerticalAlignment.Center,
        };
        button.Click += (_, _) => click();
        AutomationProperties.SetName(button, name);
        ToolTipService.SetToolTip(button, name);
        return button;
    }
}
