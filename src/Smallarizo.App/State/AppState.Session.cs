namespace Smallarizo.App;

public sealed partial class AppState
{
    public void HidePanel() => flow.Hide();

    public void FinishSession()
    {
        var slideOut = PanelHost != null;
        Notice = null;
        flow.Finish(slideOut);
        if (slideOut) _ = DropLeavingLater();
    }

    async Task DropLeavingLater()
    {
        await Task.Delay(SlideOutDuration);
        session.DropLeaving();
    }

    public void ReloadHistory() => session.ReloadHistory();

    public void ClearHistory() => session.ClearHistory();

    public Task Flush() => session.Flush(TimeSpan.FromSeconds(3));

    public void HotKey() => flow.HotKey();

    public PanelScreen Screen => flow.Screen;

    public void Escape() => flow.Escape();

    public void ClosePanel() => flow.Close();

    public void DragBegan() => flow.DragBegan();

    public void DragEndedWithoutDrop() => flow.DragEndedWithoutDrop();

    public void IdleElapsed() => flow.IdleElapsed();
}
