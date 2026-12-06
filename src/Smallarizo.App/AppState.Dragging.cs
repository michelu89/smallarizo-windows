using Smallarizo.Core;

namespace Smallarizo.App;

public sealed partial class AppState
{
    public void DropAccepted()
    {
        DropCount++;
        PanelHost?.DropReceived();
    }

    public void DropHoverChanged(Goal goal, bool entered)
    {
        if (entered)
        {
            if (dropHover.Enter(goal)) HoverChanged?.Invoke();
            return;
        }
        _ = ClearHoverLater(goal);
    }

    async Task ClearHoverLater(Goal goal)
    {
        await Task.Delay(DropHover.ExitDelay);
        if (dropHover.ClearIfStill(goal)) HoverChanged?.Invoke();
    }

    public void DragStarted(IEnumerable<ImageKind> kinds)
    {
        var hint = Texts.DragHint(kinds, Settings.OutputPreference);
        DragConversionHint = hint.Length == 0 ? null : hint;
        Notify();
    }

    public void DragFinished()
    {
        DragConversionHint = null;
        Notify();
    }

    public async void FlashUnsupportedDrag()
    {
        RejectsDrag = true;
        RejectionChanged?.Invoke(true);
        Announce?.Invoke(L.T("File type not supported"));
        await Task.Delay(1500);
        RejectsDrag = false;
        RejectionChanged?.Invoke(false);
    }
}
