namespace Smallarizo.Core;

public enum IntakeKind
{
    Screenshots,
    Drop,
    Choose,
}

public enum IntakeAction
{
    Start,
    Queue,
    Replace,
}

public static class IntakeGate
{
    public static IntakeAction Decide(PanelPhase phase, bool hasPending, IntakeKind kind) => kind switch
    {
        IntakeKind.Screenshots when phase is PanelPhase.ChoosingGoal or PanelPhase.MergeSetup || hasPending => IntakeAction.Queue,
        IntakeKind.Choose when hasPending => IntakeAction.Replace,
        _ => IntakeAction.Start,
    };

    public static bool Releases(PanelPhase phase) => phase is not (PanelPhase.ChoosingGoal or PanelPhase.MergeSetup or PanelPhase.DropZone or PanelPhase.AddingMore);
}
