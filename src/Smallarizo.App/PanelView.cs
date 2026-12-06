using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Smallarizo.Core;
using Windows.System;

namespace Smallarizo.App;

public sealed partial class PanelView
{
    public const double ContentWidth = 320;

    readonly AppState state;
    readonly StackPanel root = new() { Spacing = 12, Width = ContentWidth };
    readonly TextBlock title = Ui.Text("", 15, FontWeights.SemiBold, null, false);
    readonly Button close;
    readonly ContentControl body = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false };
    readonly ContentControl notice = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false };
    readonly PasswordPrompts passwords;
    readonly ResultCard cards;
    readonly MergeSetupView mergeSetup;
    readonly List<GoalTile> tiles = [];
    readonly bool compact;
    readonly List<GoalTile> addMoreTiles = [];
    readonly List<(Grid Grid, List<ToggleButton> Buttons, List<TargetSizeOption> Options)> sizePickers = [];
    FrameworkElement? dropState;
    FrameworkElement? addMore;
    Goal? addMoreFirst;
    string? lastAnnouncedTitle;

    public Func<nint>? ShareOwner { get; set; }

    public PanelView(AppState state, bool compact = false)
    {
        this.state = state;
        this.compact = compact;
        passwords = new PasswordPrompts(state);
        cards = new ResultCard(state);
        mergeSetup = new MergeSetupView(state, () => SizePicker(false));
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        close = Ui.CircleButton("", L.T("Close"), CloseOrCancel);
        var icon = Ui.Icon("", 14, Ui.Accent);
        icon.VerticalAlignment = VerticalAlignment.Center;
        title.VerticalAlignment = VerticalAlignment.Center;
        var header = Ui.Columns((icon, Ui.Auto), (title, Ui.Star), (close, Ui.Auto));
        if (compact) return;
        root.Children.Add(header);
        root.Children.Add(body);
        root.Children.Add(notice);
        Refresh();
    }

    public FrameworkElement Element => root;

    public event Action? DropTargetsRebuilt;

    PanelPhase Phase => state.ShownPhase;

    bool ShowsDropState => Phase == PanelPhase.DropZone || (state.Items.Count == 0 && Phase != PanelPhase.ChoosingGoal);

    public void CloseOrCancel()
    {
        switch (Phase)
        {
            case PanelPhase.ChoosingGoal:
                state.CancelGoalChoice();
                break;
            case PanelPhase.MergeSetup:
                state.CancelMerge();
                break;
            default:
                state.HidePanel();
                break;
        }
    }

    string Title()
    {
        if (Phase == PanelPhase.ChoosingGoal) return L.T("Choose a goal");
        if (Phase == PanelPhase.AddingMore) return L.T("Add more");
        if (Phase == PanelPhase.MergeSetup) return L.T("Combine into one PDF");
        if (ShowsDropState) return L.T("Drop here");
        return state.IsProcessing ? L.T("Shrinking…") : L.T("All done");
    }

    public void Refresh()
    {
        var text = Title();
        title.Text = text;
        if (text != lastAnnouncedTitle && root.XamlRoot != null)
        {
            lastAnnouncedTitle = text;
            Ui.Announce(title, text, AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent, "panel-title");
        }
        if (Phase == PanelPhase.ChoosingGoal) Show(GoalChoice());
        else if (Phase == PanelPhase.MergeSetup) Show(mergeSetup.Build());
        else if (ShowsDropState) Show(DropState());
        else
        {
            var stack = Ui.Stack(12);
            if (Phase == PanelPhase.AddingMore)
            {
                var more = AddMore();
                Ui.Detach(more);
                stack.Children.Add(more);
            }
            stack.Children.Add(Results());
            Show(stack);
        }
        notice.Content = state.Notice is string message ? NoticeRow(message) : null;
        RefreshHover();
    }

    void Show(FrameworkElement element)
    {
        if (ReferenceEquals(body.Content, element)) return;
        if (element.Parent is ContentControl owner && owner != body) owner.Content = null;
        else Ui.Detach(element);
        body.Content = element;
    }

    public void Announce(string message)
    {
        Ui.Announce(title, message, AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent, "smallarizo-announce");
    }

    public void RefreshHover()
    {
        foreach (var tile in tiles) tile.Refresh();
    }

    static FrameworkElement NoticeRow(string message)
    {
        var icon = Ui.Icon("", 14, Ui.Caution);
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 2, 0, 0);
        var row = Ui.Columns((icon, Ui.Auto), (Ui.Text(message, 13), Ui.Star));
        AutomationProperties.SetLiveSetting(row, AutomationLiveSetting.Polite);
        return row;
    }

    public void ForgetPasswordBoxes() => passwords.Forget();

    public bool HandleKey(VirtualKey key, bool control)
    {
        if (key == VirtualKey.Escape)
        {
            if (state.IsProcessing && Phase != PanelPhase.MergeSetup)
            {
                state.Cancel();
                return true;
            }
            CloseOrCancel();
            return true;
        }
        if (control && key == VirtualKey.V)
        {
            state.Paste();
            return true;
        }
        if (control && key == VirtualKey.C && state.Results.Count > 0 && !state.IsProcessing)
        {
            state.CopyResults();
            return true;
        }
        if (key == VirtualKey.Space && !control && state.Results.FirstOrDefault() is JobResult first && FocusManager.GetFocusedElement(root.XamlRoot) is not (TextBox or PasswordBox or ButtonBase))
        {
            state.OpenPreview(first);
            return true;
        }
        return false;
    }
}
