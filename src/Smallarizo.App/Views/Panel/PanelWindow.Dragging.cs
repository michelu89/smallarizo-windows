using Smallarizo.Core;
using Smallarizo.Shell;

namespace Smallarizo.App;

public sealed partial class PanelWindow
{
    public void DropReceived()
    {
        EndDragSession();
    }

    public void DragOutStarted() => dragOutActive = true;

    public void DragOutEnded()
    {
        dragOutActive = false;
        EndDragSession();
    }

    bool HandleDragEntered(DragContent content)
    {
        if (dragOutActive || !state.Settings.AutoShowPanel && !state.IsPanelPresented) return false;
        if (!content.IsSupported())
        {
            state.FlashUnsupportedDrag();
            return false;
        }
        if (!presence.DragEntered(state.DropCount)) return true;
        idleTimer.Stop();
        Log.Write("file drag reached the handle");
        state.DragStarted(content.Kinds);
        state.DragBegan();
        dragTimer.Start();
        return true;
    }

    bool HandleDropped(DragContent content)
    {
        if (dragOutActive) return false;
        if (content.Paths.Count > 0)
        {
            state.ReceiveDrop(content.Paths.ToList(), Goal.Auto);
            return true;
        }
        if (!Inbox.HasContent(content)) return false;
        state.DropAccepted();
        _ = ReceiveCopies(content);
        return true;
    }

    async Task ReceiveCopies(DragContent content)
    {
        List<string> paths;
        try
        {
            paths = await Inbox.FromDragContent(content, AppState.Inbox);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Write("drop copy failed: " + exception.GetType().Name);
            paths = [];
        }
        if (paths.Count > 0) state.ReceiveDrop(paths, Goal.Auto);
        else state.DragEndedWithoutDrop();
    }

    void PollDrag()
    {
        if (ShellActions.MouseButtonDown()) return;
        dragTimer.Stop();
        if (presence.DragReleased() is not int count) return;
        state.DragFinished();
        dispatcher.RunAfter(DragEndGrace, () =>
        {
            if (!PanelPresence.EndedWithoutDrop(count, state.DropCount)) return;
            Log.Write("file drag ended without drop");
            state.DragEndedWithoutDrop();
        });
    }

    void EndDragSession()
    {
        dragTimer.Stop();
        presence.DragEnded();
    }
}
