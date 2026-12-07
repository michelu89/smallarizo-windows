using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Smallarizo.Core;

namespace Smallarizo.App;

public sealed partial class PanelView
{
    public FrameworkElement Results()
    {
        var stack = Ui.Stack(8);
        if (state.Items.Count > 1) stack.Children.Add(BatchSummary());
        stack.Children.Add(Cards());
        foreach (var item in state.Items.Where(i => i.NeedsPassword)) stack.Children.Add(passwords.Row(item));
        if (state.Items.FirstOrDefault(i => i.Pages != null && !i.State.IsTerminal) is { Pages: var (current, total) })
        {
            stack.Children.Add(Ui.Caption(L.T("Page {0} of {1}", current, total)));
        }
        if (state.SkippedCount > 0)
        {
            stack.Children.Add(Ui.Caption(L.Plural(state.SkippedCount, "{0} files skipped (format not supported): {1}", state.SkippedCount, Formatting.NameList(state.SkippedNames))));
        }
        if (state.IsProcessing)
        {
            var done = Ui.Caption(L.T("{0} of {1} done", state.FinishedCount, state.Items.Count));
            done.VerticalAlignment = VerticalAlignment.Center;
            var cancel = new Button { Content = L.T("Cancel"), FontSize = 12, Padding = new Thickness(10, 3, 10, 4), MinHeight = 0 };
            cancel.Click += (_, _) => state.Cancel();
            stack.Children.Add(Ui.Columns((done, Ui.Star), (cancel, Ui.Auto)));
        }
        else if (state.Results.Count > 0)
        {
            if (state.MailOffer && !compact) stack.Children.Add(MailOffer());
            if (state.CanMerge && !state.MailOffer && !compact)
            {
                var merge = Ui.Button(L.T("Combine into one PDF"), state.RequestMerge, "", false, L.T("All files as one PDF – you choose order and size next."));
                stack.Children.Add(merge);
            }
            stack.Children.Add(ActionRow());
        }
        return stack;
    }

    FrameworkElement Cards()
    {
        var list = Ui.Stack(8);
        foreach (var item in state.Items) list.Children.Add(cards.Build(item, state.Items.Count == 1));
        if (state.Items.Count <= (compact ? 2 : 5)) return list;
        return new ScrollViewer { Content = list, Height = compact ? 150 : 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 12, 0) };
    }

    FrameworkElement BatchSummary()
    {
        var sizes = Ui.Text($"{Formatting.Bytes(state.TotalOriginalBytes)} → {Formatting.Bytes(state.TotalOutputBytes)}", 13, null, null, false);
        var reduction = Ui.Text(state.SavedFraction >= 0.005 ? Formatting.ReductionLabel(state.SavedFraction) : "", 13, FontWeights.SemiBold, null, false);
        var stack = Ui.Stack(2, Orientation.Vertical, Ui.Columns((sizes, Ui.Star), (reduction, Ui.Auto)));
        if (!state.IsProcessing && state.ResultDescription is ResultDescription description) stack.Children.Add(Ui.Caption(description.Text()));
        var area = new Grid { Padding = new Thickness(4, 0, 4, 0), Background = Ui.Solid(Microsoft.UI.Colors.Transparent), Children = { stack } };
        if (!state.IsProcessing)
        {
            DragOut.Enable(area, () => state.ResultPaths, state.DragOutStarted, state.DragOutEnded);
            ToolTipService.SetToolTip(area, L.T("Drag out: all files at once"));
            AutomationProperties.SetHelpText(area, L.T("Drags all files out at once."));
        }
        return area;
    }

    FrameworkElement MailOffer()
    {
        var shrink = Ui.Button(L.T("Shrink to 5 MB for email"), state.ShrinkForMail, null, true);
        var stack = Ui.Stack(6, Orientation.Vertical,
            Ui.Text(L.T("{0} in total – too large for many mailboxes.", Formatting.Bytes(state.TotalOutputBytes)), 13),
            shrink,
            Ui.Caption(L.T("As good as possible up to 5 MB")),
            Ui.Link(L.T("Attach as they are"), state.ComposeMail));
        return Ui.Card(stack);
    }

    FrameworkElement ActionRow()
    {
        var pasted = state.HasPastedResults;
        var share = Ui.Button(L.T("Share"), () => state.Share(ShareOwner?.Invoke()), "", !pasted, L.T("Share with other apps"), true);
        var mail = Ui.Button(L.T("Email"), state.Mail, "", false, L.T("New email with the files"), true);
        var copy = Ui.Button(L.T("Copy"), state.CopyResults, "", pasted, L.T("Copy (Ctrl+C)"), true);
        var all = compact ? new[] { share, copy } : new[] { share, mail, copy };
        foreach (var button in all) button.MinHeight = 48;
        var buttons = Ui.EqualColumns(8, all);
        var hint = Ui.Caption(L.T("Or drag the file out"));
        hint.VerticalAlignment = VerticalAlignment.Center;
        var reveal = Ui.Link(L.T("Show in Explorer"), state.RevealInExplorer);
        var done = compact ? Ui.Link(L.T("Remove"), state.RemoveAll) : Ui.Link(L.T("Done"), state.FinishSession);
        var footer = Ui.Columns((hint, Ui.Star), (reveal, Ui.Auto), (done, Ui.Auto));
        footer.ColumnSpacing = 12;
        return Ui.Stack(8, Orientation.Vertical, buttons, footer);
    }
}
