namespace Smallarizo.Sessions;

public sealed class PanelPresence
{
    TimeSpan idle;
    TimeSpan? timeout;
    bool dragging;
    int dropsAtDragStart;

    public bool IsCounting => timeout != null;

    public bool IsDragging => dragging;

    public void ResultShown(TimeSpan after, bool pinned)
    {
        idle = TimeSpan.Zero;
        timeout = pinned ? null : after;
    }

    public void StopCounting() => timeout = null;

    public bool Tick(TimeSpan interval, bool inUse)
    {
        if (timeout is not TimeSpan limit) return false;
        idle = inUse ? TimeSpan.Zero : idle + interval;
        if (idle < limit) return false;
        timeout = null;
        return true;
    }

    public bool DragEntered(int drops)
    {
        if (dragging) return false;
        dragging = true;
        dropsAtDragStart = drops;
        timeout = null;
        return true;
    }

    public int? DragReleased()
    {
        if (!dragging) return null;
        dragging = false;
        return dropsAtDragStart;
    }

    public void DragEnded() => dragging = false;

    public static bool EndedWithoutDrop(int dropsAtStart, int dropsNow) => dropsAtStart == dropsNow;
}
