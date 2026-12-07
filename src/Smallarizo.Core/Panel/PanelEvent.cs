namespace Smallarizo.Core;

public readonly record struct PanelEvent(PanelEventKind Kind, bool Flag = false)
{
    public static PanelEvent JobsFinished(bool hasItems) => new(PanelEventKind.JobsFinished, hasItems);

    public static PanelEvent MailPressed(bool overLimit) => new(PanelEventKind.MailPressed, overLimit);

    public static PanelEvent HotKey(bool hasItems) => new(PanelEventKind.HotKey, hasItems);

    public static implicit operator PanelEvent(PanelEventKind kind) => new(kind);
}
