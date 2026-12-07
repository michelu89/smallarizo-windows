namespace Smallarizo.Core;

public sealed class PanelMachine
{
    public PanelPhase Phase { get; private set; } = PanelPhase.Hidden;
    public PanelPhase? BeforeDrag { get; private set; }
    public PanelPhase? BeforeGoal { get; private set; }
    public bool IsWorkingInBackground { get; private set; }

    public event Action<PanelPhase, PanelPhase, PanelEvent>? Changed;

    public PanelMachine Copy() => new() { Phase = Phase, BeforeDrag = BeforeDrag, BeforeGoal = BeforeGoal, IsWorkingInBackground = IsWorkingInBackground };

    public PanelPhase Handle(PanelEvent e)
    {
        var old = Phase;
        switch (e.Kind)
        {
            case PanelEventKind.DragBegan:
            case PanelEventKind.DragBeganWithResults:
                if (Phase != PanelPhase.DropZone && Phase != PanelPhase.AddingMore) BeforeDrag = Phase;
                if (Phase == PanelPhase.Working) IsWorkingInBackground = true;
                Phase = e.Kind == PanelEventKind.DragBegan ? PanelPhase.DropZone : PanelPhase.AddingMore;
                break;
            case PanelEventKind.DragEndedWithoutDrop:
                Phase = IsWorkingInBackground ? PanelPhase.Working : (BeforeDrag ?? PanelPhase.Hidden);
                if (Phase == PanelPhase.MailOffer) Phase = PanelPhase.Results;
                BeforeDrag = null;
                break;
            case PanelEventKind.Dropped:
            case PanelEventKind.GoalChosen:
                Phase = PanelPhase.Working;
                BeforeDrag = null;
                IsWorkingInBackground = false;
                break;
            case PanelEventKind.FilesChosen:
                if (Phase != PanelPhase.ChoosingGoal) BeforeGoal = ReturnAfterGoal();
                Phase = PanelPhase.ChoosingGoal;
                BeforeDrag = null;
                break;
            case PanelEventKind.GoalCancelled:
                if (Phase == PanelPhase.ChoosingGoal) Phase = BeforeGoal ?? PanelPhase.Hidden;
                break;
            case PanelEventKind.JobsFinished:
                IsWorkingInBackground = false;
                var finished = e.Flag ? PanelPhase.Results : PanelPhase.DropZone;
                if (BeforeGoal == PanelPhase.Working) BeforeGoal = e.Flag ? PanelPhase.Results : null;
                if (Phase == PanelPhase.Working)
                {
                    Phase = finished;
                }
                else if ((Phase == PanelPhase.DropZone || Phase == PanelPhase.AddingMore) && BeforeDrag == PanelPhase.Working)
                {
                    BeforeDrag = finished;
                }
                break;
            case PanelEventKind.ClosePressed:
            case PanelEventKind.ShareCompleted:
            case PanelEventKind.MailCompleted:
            case PanelEventKind.DragOutSucceeded:
            case PanelEventKind.AllItemsRemoved:
                Phase = PanelPhase.Hidden;
                BeforeDrag = null;
                break;
            case PanelEventKind.MailPressed:
                if (e.Flag && (Phase == PanelPhase.Results || Phase == PanelPhase.MailOffer)) Phase = PanelPhase.MailOffer;
                break;
            case PanelEventKind.MailOfferDismissed:
                if (Phase == PanelPhase.MailOffer) Phase = PanelPhase.Results;
                break;
            case PanelEventKind.IdleTimeout:
                if (Phase is PanelPhase.Results or PanelPhase.MailOffer or PanelPhase.ChoosingGoal
                    || (Phase == PanelPhase.DropZone && BeforeDrag is null))
                {
                    Phase = PanelPhase.Hidden;
                }
                break;
            case PanelEventKind.HotKey:
                Phase = Phase.IsVisible() ? PanelPhase.Hidden : (e.Flag ? PanelPhase.Results : PanelPhase.DropZone);
                BeforeDrag = null;
                break;
            case PanelEventKind.ShowResults:
                if (Phase != PanelPhase.Working) Phase = PanelPhase.Results;
                break;
            case PanelEventKind.MergeRequested:
                if (Phase is PanelPhase.Results or PanelPhase.MailOffer) Phase = PanelPhase.MergeSetup;
                break;
            case PanelEventKind.MergeCancelled:
                if (Phase == PanelPhase.MergeSetup) Phase = PanelPhase.Results;
                break;
        }
        if (Phase is not (PanelPhase.ChoosingGoal or PanelPhase.DropZone or PanelPhase.AddingMore)) BeforeGoal = null;
        if (old != Phase) Changed?.Invoke(old, Phase, e);
        return Phase;
    }

    PanelPhase? ReturnAfterGoal()
    {
        if (IsWorkingInBackground || Phase == PanelPhase.Working || BeforeDrag == PanelPhase.Working) return PanelPhase.Working;
        if (Phase is PanelPhase.Results or PanelPhase.MailOffer or PanelPhase.MergeSetup or PanelPhase.AddingMore) return PanelPhase.Results;
        return BeforeDrag is PanelPhase.Results or PanelPhase.MailOffer ? PanelPhase.Results : null;
    }
}
