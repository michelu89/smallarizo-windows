using Smallarizo.Core;

namespace Smallarizo.App;

public sealed partial class AppState
{
    public void HidePanel()
    {
        PendingPaths = [];
        Send(PanelEventKind.ClosePressed);
    }

    public void FinishSession()
    {
        Cancel();
        var finished = Items.Select(i => i.Id).ToList();
        SkippedCount = 0;
        SessionBatchCount = 0;
        Notice = null;
        SessionPasswords.Clear();
        MergeInfos.Clear();
        MergeOrder = [];
        PastedSources.Clear();
        SwappedItems.Clear();
        FormatUndo.Clear();
        SkippedNames.Clear();
        Send(PanelEventKind.ClosePressed);
        if (PanelHost == null)
        {
            Items.Clear();
            return;
        }
        leavingItems.UnionWith(finished);
        _ = DropLeavingLater();
    }

    async Task DropLeavingLater()
    {
        await Task.Delay(SlideOutDuration);
        DropLeavingItems();
    }

    void DropLeavingItems()
    {
        if (leavingItems.Count == 0) return;
        Items.RemoveAll(i => leavingItems.Contains(i.Id));
        leavingItems.Clear();
        Notify();
    }

    public void ReloadHistory()
    {
        _ = ReloadHistoryAsync();
    }

    async Task ReloadHistoryAsync()
    {
        History = await Task.Run(() => HistoryStore.Entries());
        Notify();
    }

    public void ClearHistory()
    {
        HistoryStore.RemoveAll();
        History = [];
        Notify();
    }

    public void HotKey() => Send(PanelEvent.HotKey(Items.Count > 0));
}
