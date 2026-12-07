using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Smallarizo.Core;
using Smallarizo.Storage;
using static Smallarizo.App.SettingsControls;

namespace Smallarizo.App;

public sealed partial class SettingsWindow
{
    FrameworkElement Saving()
    {
        var settings = state.Settings;
        var stack = Ui.Stack(8);
        var save = Ui.Stack(10);
        save.Children.Add(Labeled(L.T("Save location"), Choice([
            (SaveMode.TemporaryOnly, L.T("Keep ready to drag out only")),
            (SaveMode.NextToOriginal, L.T("Save next to the original (-small)")),
            (SaveMode.ToFolder, L.T("Save to folder"))], settings.SaveMode, v => settings.SaveMode = v)));
        if (settings.SaveMode == SaveMode.ToFolder)
        {
            var folder = settings.OutputFolder;
            var path = Ui.Caption(folder ?? "");
            path.TextWrapping = TextWrapping.NoWrap;
            path.VerticalAlignment = VerticalAlignment.Center;
            var choose = new Button { Content = folder == null ? L.T("Choose folder…") : L.T("Change…"), FontSize = 12 };
            choose.Click += async (_, _) =>
            {
                if (await FilePickers.ChooseFolder(WindowHandle) is string picked) settings.OutputFolder = picked;
            };
            var label = Ui.Text(L.T("Destination folder"), 14);
            label.VerticalAlignment = VerticalAlignment.Center;
            save.Children.Add(Ui.Columns((label, Ui.Auto), (path, Ui.Star), (choose, Ui.Auto)));
        }
        stack.Children.Add(Ui.Card(save, 16));

        stack.Children.Add(Header(L.T("File format")));
        var formats = new RadioButtons { Header = L.T("Output format") };
        var preferences = Enum.GetValues<OutputPreference>();
        foreach (var preference in preferences)
        {
            formats.Items.Add(Ui.Stack(1, Orientation.Vertical, Ui.Text(preference.Title(), 14), Ui.Caption(preference.Caption())));
        }
        formats.SelectedIndex = Array.IndexOf(preferences, settings.OutputPreference);
        formats.SelectionChanged += (_, _) =>
        {
            if (formats.SelectedIndex >= 0) settings.OutputPreference = preferences[formats.SelectedIndex];
        };
        var examples = new Grid { ColumnSpacing = 8, RowSpacing = 3 };
        examples.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        examples.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        examples.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var rows = settings.OutputPreference.Examples();
        for (var i = 0; i < rows.Length; i++)
        {
            examples.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var cells = new FrameworkElement[] { Ui.Caption(rows[i].Item1), Ui.Icon("", 10, Ui.Secondary), Ui.Caption(rows[i].Item2) };
            for (var c = 0; c < cells.Length; c++)
            {
                Grid.SetRow(cells[c], i);
                Grid.SetColumn(cells[c], c);
                examples.Children.Add(cells[c]);
            }
        }
        AutomationProperties.SetName(examples, L.T("Examples"));
        stack.Children.Add(Section(formats, examples));

        stack.Children.Add(Header(L.T("Size limit")));
        var size = new NumberBox
        {
            Value = settings.CustomTargetMB,
            Minimum = 0.1,
            Maximum = 100,
            SmallChange = settings.CustomTargetMB < 1 ? 0.1 : settings.CustomTargetMB < 10 ? 0.5 : 5,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
            NumberFormatter = new Windows.Globalization.NumberFormatting.DecimalFormatter { FractionDigits = 1, IntegerDigits = 1 },
            Width = 160,
        };
        var bytes = Ui.Caption(Formatting.Bytes(TargetSizeChoice.Custom.Bytes(settings.CustomTargetMB)));
        bytes.VerticalAlignment = VerticalAlignment.Center;
        size.ValueChanged += (_, e) =>
        {
            if (double.IsNaN(e.NewValue)) return;
            settings.CustomTargetMB = e.NewValue;
            bytes.Text = Formatting.Bytes(TargetSizeChoice.Custom.Bytes(settings.CustomTargetMB));
            size.SmallChange = settings.CustomTargetMB < 1 ? 0.1 : settings.CustomTargetMB < 10 ? 0.5 : 5;
        };
        AutomationProperties.SetName(size, L.T("Size limit in MB"));
        var label2 = Ui.Text(L.T("Custom size for “Fit to size”"), 14);
        label2.VerticalAlignment = VerticalAlignment.Center;
        stack.Children.Add(Ui.Card(Ui.Columns((label2, Ui.Star), (bytes, Ui.Auto), (size, Ui.Auto)), 16));

        stack.Children.Add(Header(L.T("Location")));
        var location = Ui.Stack(10);
        location.Children.Add(FolderRow(L.T("Results"), AppFolders.Results));
        if (settings.SaveMode == SaveMode.ToFolder && settings.OutputFolder is string output) location.Children.Add(FolderRow(L.T("Also saved in"), output));
        if (settings.SaveMode == SaveMode.NextToOriginal) location.Children.Add(Ui.Caption(L.IsGerman ? L.T("Also next to each original, with “-klein” in the name.") : L.T("Also next to each original, with “-small” in the name.")));
        location.Children.Add(Ui.Caption(L.T("Results are deleted after 24 hours; the folder stays under 2 GB.")));
        var delete = new Button { Content = L.T("Delete results now") };
        delete.Click += async (_, _) =>
        {
            state.Clear();
            removedCount = await Task.Run(() => Cleanup.RemoveAllResults() + AppState.Inbox.RemoveAll());
            state.ReloadHistory();
            RebuildIfNeeded();
        };
        var deleteRow = Ui.Stack(12, Orientation.Horizontal, delete);
        if (removedCount is int count)
        {
            var removed = Ui.Caption(L.T("{0} removed", count));
            removed.VerticalAlignment = VerticalAlignment.Center;
            deleteRow.Children.Add(removed);
        }
        location.Children.Add(deleteRow);
        stack.Children.Add(Ui.Card(location, 16));
        return stack;
    }
}
