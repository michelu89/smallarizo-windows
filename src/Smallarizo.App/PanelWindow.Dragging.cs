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
        if (dragSessionActive) return true;
        dragSessionActive = true;
        dropCountAtDragStart = state.DropCount;
        idleTimer.Stop();
        Log.Write("file drag reached the handle");
        state.DragStarted(content.Kinds);
        state.Send(state.Items.Count == 0 ? PanelEventKind.DragBegan : PanelEventKind.DragBeganWithResults);
        dragTimer.Start();
        return true;
    }

    bool HandleDropped(DragContent content)
    {
        if (dragOutActive) return false;
        var paths = content.Paths.Count > 0 ? content.Paths.ToList() : Inbox.FromDragContent(content, AppState.NewInboxFolder());
        if (paths.Count == 0) return false;
        state.ReceiveDrop(paths, Goal.Auto);
        return true;
    }

    void PollDrag()
    {
        if (ShellActions.MouseButtonDown()) return;
        dragTimer.Stop();
        if (!dragSessionActive) return;
        dragSessionActive = false;
        state.DragFinished();
        var count = dropCountAtDragStart;
        dispatcher.RunAfter(DragEndGrace, () =>
        {
            if (state.DropCount != count) return;
            Log.Write("file drag ended without drop");
            state.Send(PanelEventKind.DragEndedWithoutDrop);
            if (state.Phase == PanelPhase.Results) ResultShown(AppState.IdleTimeout);
        });
    }

    void EndDragSession()
    {
        dragTimer.Stop();
        dragSessionActive = false;
    }
}
