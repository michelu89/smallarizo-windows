using Smallarizo.Core;
using Smallarizo.Imaging;

namespace Smallarizo.App;

public sealed partial class AppState
{
    public void Remove(Guid itemId)
    {
        var item = Item(itemId);
        if (item == null) return;
        DeleteResultLater(item);
        Items.Remove(item);
        Notify();
        if (Items.Count == 0) Send(PanelEventKind.AllItemsRemoved);
    }

    public void RemoveAll()
    {
        foreach (var item in Items) DeleteResultLater(item);
        Cancel();
        Items.Clear();
        Send(PanelEventKind.AllItemsRemoved);
    }

    void DeleteResultLater(FileItem item)
    {
        if (item.Result is not JobResult result) return;
        var path = result.OutputPath;
        var delay = RemovalDelay;
        _ = Task.Run(async () =>
        {
            if (delay > TimeSpan.Zero) await Task.Delay(delay);
            resultStore.Remove(path);
        });
    }

    public void OpenPreview(JobResult result) => ComparisonRequested?.Invoke(result, false);

    public void OpenComparison(JobResult? result = null)
    {
        result ??= Results.FirstOrDefault(r => r.PassThrough == null) ?? Results.FirstOrDefault();
        if (result != null) ComparisonRequested?.Invoke(result, true);
    }

    public void Unlock(Guid itemId, string password)
    {
        var item = Item(itemId);
        if (item == null) return;
        Items.Remove(item);
        SessionPasswords[item.SourcePath] = password;
        RunBatch(token => Process(new[] { item.SourcePath }, item.Goal, password, null, token));
    }

    public bool CanKeepOriginalFormat(JobResult result) =>
        result.PassThrough == null && result.OutputKind != result.SourceKind && result.SourceKind.IsRaster()
        && ImageEngine.CanWrite(result.SourceKind) && result.SourceKind is not (ImageKind.Bmp or ImageKind.Gif);

    public void KeepOriginalFormat(Guid itemId)
    {
        var item = Item(itemId);
        if (item == null) return;
        FormatUndo[item.SourcePath] = item.Copy();
        Items.Remove(item);
        Notify();
        RunBatch(token => Process(new[] { item.SourcePath }, item.Goal, SessionPasswords.GetValueOrDefault(item.SourcePath), OutputPreference.KeepOriginal, token));
    }

    public void UndoKeepOriginal(Guid itemId)
    {
        var index = Items.FindIndex(i => i.Id == itemId);
        if (index < 0 || !FormatUndo.Remove(Items[index].SourcePath, out var previous)) return;
        Items[index] = previous;
        Notify();
    }

    public void SwapQuality(Guid itemId)
    {
        var item = Item(itemId);
        if (item?.Result?.Swapped(geometry) is not JobResult swapped) return;
        item.State = JobState.Finished(swapped);
        if (!SwappedItems.Remove(itemId)) SwappedItems.Add(itemId);
        Log.Write("quality swapped");
        Notify();
    }

    public long? TotalAfterSwap(JobResult result) =>
        result.Alternative is ResultAlternative alternative ? TotalOutputBytes - result.OutputBytes + alternative.OutputBytes : null;

    public long? TargetLimit(FileItem item)
    {
        if (MergeInfos.TryGetValue(item.SourcePath, out var merge)) return merge.Target;
        if (item.Goal != Goal.CustomSize && item.Goal.TargetBytes() == null) return null;
        return BatchTarget;
    }

    void PrepareBetterQuality(JobResult result, Goal goal)
    {
        if (goal != Goal.Smallest || result.Alternative != null || result.Level?.SacrificesQuality() != true) return;
        var source = result.SourcePath;
        var resultId = result.JobId;
        _ = Task.Run(async () =>
        {
            var resolved = intake.Resolve(new[] { source });
            var jobs = Job.Batch(resolved.Items, Goal.Auto);
            await foreach (var e in alternativeScheduler.Run(jobs))
            {
                if (e.Kind != JobEventKind.Finished || e.Result is not JobResult better || better.PassThrough != null
                    || better.OutputBytes <= result.OutputBytes || better.Level is not QualityLevel level) continue;
                var alternative = new ResultAlternative(better.OutputPath, better.OutputKind, better.OutputBytes, level);
                Post(() => Attach(alternative, resultId));
            }
        });
    }

    static void Post(Action action)
    {
        if (App.Dispatcher is { } dispatcher) dispatcher.TryEnqueue(() => action());
        else action();
    }

    void Attach(ResultAlternative alternative, Guid resultId)
    {
        var item = Items.FirstOrDefault(i => i.Result?.JobId == resultId);
        if (item?.Result is not JobResult current) return;
        item.State = JobState.Finished(current with { Alternative = alternative });
        Notify();
    }
}
