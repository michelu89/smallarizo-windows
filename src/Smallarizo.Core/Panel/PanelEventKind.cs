namespace Smallarizo.Core;

public enum PanelEventKind
{
    DragBegan,
    DragBeganWithResults,
    DragEndedWithoutDrop,
    Dropped,
    FilesChosen,
    GoalChosen,
    GoalCancelled,
    JobsFinished,
    ClosePressed,
    AllItemsRemoved,
    ShareCompleted,
    MailCompleted,
    MailPressed,
    MailOfferDismissed,
    DragOutSucceeded,
    IdleTimeout,
    HotKey,
    ShowResults,
    MergeRequested,
    MergeCancelled,
}
