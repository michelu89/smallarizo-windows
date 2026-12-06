using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Smallarizo.Core;
using Windows.System;

namespace Smallarizo.App;

public sealed class ResultCard(AppState state)
{
    public FrameworkElement Build(FileItem item, bool showsDescription)
    {
        var name = Ui.Text(item.Result is JobResult r ? Path.GetFileName(r.OutputPath) : item.Name, 13, FontWeights.Medium, null, false, 1);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var info = Ui.Stack(2, Orientation.Vertical, name);
        foreach (var line in Detail(item, showsDescription)) info.Children.Add(line);
        info.VerticalAlignment = VerticalAlignment.Center;
        var thumb = ProgressThumbnail(item);
        var main = Ui.Columns((thumb, Ui.Auto), (info, Ui.Star));
        main.ColumnSpacing = 12;
        main.Background = Ui.Solid(Microsoft.UI.Colors.Transparent);
        if (item.Result is JobResult result)
        {
            DragOut.Enable(main, () => new[] { result.OutputPath }, state.DragOutStarted, state.DragOutEnded);
            main.Tapped += (_, _) =>
            {
                var alt = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
                if (alt) state.OpenComparison(result);
                else state.OpenPreview(result);
            };
            ToolTipService.SetToolTip(main, L.T("Click: before/after · Drag out to share · Alt+click: loupe with zoom · Space: preview"));
            AutomationProperties.SetHelpText(main, L.T("Drag into another app to share."));
        }
        AutomationProperties.SetName(main, item.Name);
        var columns = new List<(UIElement, GridLength)> { (main, Ui.Star) };
        if (item.State.IsTerminal)
        {
            var remove = Ui.CircleButton("", L.T("Remove"), () => state.Remove(item.Id), 20);
            columns.Add((remove, Ui.Auto));
        }
        var top = Ui.Columns([.. columns]);
        top.ColumnSpacing = 10;
        var card = Ui.Stack(6, Orientation.Vertical, top);
        if (item.Result is JobResult finished)
        {
            var quality = QualityRow(item, finished);
            quality.Margin = new Thickness(56, 0, 0, 0);
            card.Children.Add(quality);
        }
        return Ui.Card(card);
    }

    IEnumerable<UIElement> Detail(FileItem item, bool showsDescription)
    {
        switch (item.State.Status)
        {
            case JobStatus.Finished when item.Result is JobResult result:
                var sizes = $"{Formatting.Bytes(result.OriginalBytes)} → {Formatting.Bytes(result.OutputBytes)}";
                var line = Ui.Stack(6, Orientation.Horizontal, Ui.Text(sizes, 12, null, null, false));
                if (result.SavedFraction >= 0.005) line.Children.Add(Ui.Text(Formatting.ReductionLabel(result.SavedFraction), 12, FontWeights.SemiBold, null, false));
                yield return line;
                state.MergeInfos.TryGetValue(item.SourcePath, out var merge);
                if (merge != null) yield return Ui.Caption(L.T("{0} pages from {1} files", merge.PageCount, merge.SourceCount));
                var target = merge?.Target ?? (showsDescription ? state.BatchTarget : null);
                if (Core.ResultDescription.Describe(new[] { result }, target) is ResultDescription description)
                {
                    var text = Ui.Caption(description.Text());
                    text.MaxLines = 2;
                    yield return text;
                }
                if (result.Notes.Contains(ResultNote.PdfA)) yield return Ui.Small(L.T("Note: PDF/A conformance may no longer be valid"));
                if (merge != null)
                {
                    foreach (var note in merge.Notes.OrderBy(n => n.ToString(), StringComparer.Ordinal)) yield return Ui.Small(note.Message());
                }
                if (item.SavedPath is string saved)
                {
                    var savedText = state.Settings.SaveMode == SaveMode.ToFolder
                        ? L.T("Saved in “{0}”", Path.GetFileName(Path.GetDirectoryName(saved)) ?? "")
                        : L.T("Saved next to the original: {0}", Path.GetFileName(saved));
                    yield return Ui.Text(savedText, 11, null, Ui.Secondary, false, 1);
                }
                break;
            case JobStatus.Failed:
                yield return Ui.Caption((item.State.Error ?? CompressionError.EncodingFailed).Message(), Ui.Caution);
                if (item.State.Error == CompressionError.CodecMissing)
                {
                    yield return Ui.Link(L.T("Get it in the Microsoft Store"), () => _ = Windows.System.Launcher.LaunchUriAsync(new Uri("ms-windows-store://pdp/?ProductId=9PMMSR1CGPWG")));
                }
                break;
            case JobStatus.Cancelled:
                yield return Ui.Caption(L.T("Cancelled"));
                break;
            case JobStatus.Downloading:
                yield return Ui.Caption(L.T("Downloading from the cloud"));
                break;
            default:
                yield return Ui.Caption(L.T("Shrinking…"));
                break;
        }
    }

    static FrameworkElement ProgressThumbnail(FileItem item)
    {
        var grid = new Grid { Width = 44, Height = 44 };
        grid.Children.Add(Ui.Square(item.Thumbnail, 44, 8));
        if (!item.State.IsTerminal)
        {
            grid.Children.Add(new Border { CornerRadius = new CornerRadius(8), Background = Ui.Solid(Windows.UI.Color.FromArgb(0x40, 0, 0, 0)) });
            var ring = new ProgressRing
            {
                Width = 26,
                Height = 26,
                IsIndeterminate = item.State.Status != JobStatus.Running || item.State.Progress <= 0,
                Value = item.State.Progress * 100,
                Foreground = Ui.Solid(Microsoft.UI.Colors.White),
            };
            grid.Children.Add(ring);
        }
        var badge = item.State.Status switch
        {
            JobStatus.Failed => Ui.Icon("", 14, Ui.Caution),
            JobStatus.Downloading => Ui.Icon("", 14, Ui.Accent),
            _ => null,
        };
        if (badge != null)
        {
            badge.HorizontalAlignment = HorizontalAlignment.Right;
            badge.VerticalAlignment = VerticalAlignment.Bottom;
            badge.Margin = new Thickness(0, 0, -4, -4);
            grid.Children.Add(badge);
        }
        AutomationProperties.SetName(grid, item.Name);
        AutomationProperties.SetItemStatus(grid, item.State.Status switch
        {
            JobStatus.Downloading => L.T("Downloading from the cloud"),
            JobStatus.Failed => (item.State.Error ?? CompressionError.EncodingFailed).Message(),
            _ => Formatting.Percent(item.State.Progress),
        });
        return grid;
    }

    FrameworkElement QualityRow(FileItem item, JobResult result)
    {
        var stack = Ui.Stack(4);
        if (result.Level is QualityLevel level)
        {
            var dot = new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 7, Height = 7, Fill = Ui.Solid(level.Color()), VerticalAlignment = VerticalAlignment.Center };
            var label = Ui.Stack(5, Orientation.Horizontal, dot, Ui.Small(level.Title()));
            AutomationProperties.SetName(label, L.T("Quality: {0}", level.Title()));
            var row = Ui.Stack(8, Orientation.Horizontal, label);
            if (result.PassThrough == null) row.Children.Add(Ui.Link(L.T("Compare"), () => state.OpenPreview(result), 11, L.T("View original and result side by side")));
            stack.Children.Add(row);
        }
        if (FormatRow(item, result) is FrameworkElement format) stack.Children.Add(format);
        if (result.Alternative is ResultAlternative alternative && !state.IsProcessing)
        {
            var swappedBack = state.SwappedItems.Contains(item.Id);
            if (result.OffersBetterQuality || swappedBack)
            {
                var text = swappedBack
                    ? L.T("Use smaller version ({0})", Formatting.Bytes(alternative.OutputBytes))
                    : L.T("Use better quality ({0})", Formatting.Bytes(alternative.OutputBytes));
                stack.Children.Add(Ui.Link(text, () => state.SwapQuality(item.Id)));
                if (!swappedBack && state.TargetLimit(item) is long limit && state.TotalAfterSwap(result) is long total && total > limit)
                {
                    stack.Children.Add(Ui.Small(L.T("Then over {0}", Formatting.Bytes(limit)), Ui.Caution));
                }
            }
        }
        return stack;
    }

    FrameworkElement? FormatRow(FileItem item, JobResult result)
    {
        var converted = result.PassThrough == null && result.OutputKind != result.SourceKind;
        state.FormatUndo.TryGetValue(item.SourcePath, out var undo);
        var keptSmaller = result.Notes.Contains(ResultNote.WebpWouldBeLarger);
        if (!converted && undo == null && !keptSmaller) return null;
        var row = new VariableWrap();
        if (keptSmaller)
        {
            var kept = Ui.Small(L.T("{0} kept – WebP would be larger", result.OutputKind.DisplayName()));
            ToolTipService.SetToolTip(kept, L.T("For this image WebP is larger at the same quality, so it stays {0}.", result.OutputKind.DisplayName()));
            row.Add(kept);
        }
        if (converted)
        {
            var explanation = Texts.Explanation(result);
            var badge = new Border
            {
                Padding = new Thickness(6, 1, 6, 2),
                CornerRadius = new CornerRadius(8),
                Background = Ui.AccentTint(0x26),
                Child = Ui.Text($"{result.SourceKind.DisplayName()} → {result.OutputKind.DisplayName()}", 11, FontWeights.SemiBold, null, false),
            };
            ToolTipService.SetToolTip(badge, explanation);
            AutomationProperties.SetName(badge, L.T("Converted from {0} to {1}: {2}", result.SourceKind.DisplayName(), result.OutputKind.DisplayName(), explanation));
            row.Add(badge);
        }
        if (converted && state.CanKeepOriginalFormat(result) && !state.IsProcessing)
        {
            row.Add(Ui.Link(L.T("Keep original format"), () => state.KeepOriginalFormat(item.Id), 11, L.T("Compress again, but as {0}", result.SourceKind.DisplayName())));
        }
        if (undo?.Result is JobResult previous && !state.IsProcessing)
        {
            row.Add(Ui.Link(L.T("Back to {0} ({1})", previous.OutputKind.DisplayName(), Formatting.Bytes(previous.OutputBytes)), () => state.UndoKeepOriginal(item.Id), 11));
        }
        return row.Element;
    }

    sealed class VariableWrap
    {
        readonly StackPanel lines = new() { Spacing = 2 };

        public void Add(FrameworkElement element)
        {
            element.HorizontalAlignment = HorizontalAlignment.Left;
            lines.Children.Add(element);
        }

        public FrameworkElement Element => lines;
    }
}
