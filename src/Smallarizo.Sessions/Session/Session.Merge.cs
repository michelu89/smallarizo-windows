using Smallarizo.Core;
using Smallarizo.Pdf;

namespace Smallarizo.Sessions;

public sealed partial class Session
{
    List<Guid> mergeOrder = [];
    CancellationTokenSource? merging;

    public IReadOnlyList<Guid> MergeOrder => mergeOrder;
    public bool MergeFitsSize { get; set; }
    public bool IsMerging => merging != null;

    public IReadOnlyList<FileItem> MergeCandidates => items.Where(i => i.Result != null).ToList();

    public bool CanMerge => !IsProcessing && MergeCandidates.Count >= 2;

    public IReadOnlyList<FileItem> MergeItems => mergeOrder.Select(id => items.FirstOrDefault(i => i.Id == id && i.Result != null)).OfType<FileItem>().ToList();

    public bool PrepareMerge()
    {
        if (!CanMerge) return false;
        mergeOrder = MergeCandidates.Select(i => i.Id).ToList();
        return true;
    }

    public void MoveMergeItem(Guid id, int delta)
    {
        var index = mergeOrder.IndexOf(id);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= mergeOrder.Count) return;
        (mergeOrder[index], mergeOrder[target]) = (mergeOrder[target], mergeOrder[index]);
        Notify();
    }

    public void MoveMergeItemTo(Guid id, int target)
    {
        var index = mergeOrder.IndexOf(id);
        if (index < 0) return;
        mergeOrder.RemoveAt(index);
        mergeOrder.Insert(Math.Clamp(target, 0, mergeOrder.Count), id);
        Notify();
    }

    public void CancelMerge() => merging?.Cancel();

    public async Task<(string Path, Goal Goal)?> MergeAsync(string fileName)
    {
        var sources = MergeItems.Select(i => i.Result).OfType<JobResult>()
            .Select(r => new MergeSource(r.SourcePath, r.SourceKind, Password(r.SourcePath))).ToList();
        if (sources.Count < 2 || IsMerging) return null;
        var goal = MergeFitsSize ? Goal.CustomSize : Goal.Auto;
        var target = GoalSpec.For(goal, settings.TargetBytes).TargetBytes;
        var outputPath = Path.Combine(services.Inbox.NewSlot(), Path.GetFileName(fileName));
        using var source = new CancellationTokenSource();
        merging = source;
        Notify();
        Log.Write($"merge: {sources.Count} sources");
        try
        {
            var merged = await Task.Run(() => services.Merge(sources, outputPath, source.Token), source.Token);
            source.Token.ThrowIfCancellationRequested();
            mergeInfos[merged.Path] = new MergeInfo(merged.PageCount, sources.Count, merged.Notes, target);
            return (merged.Path, goal);
        }
        catch (OperationCanceledException)
        {
            services.Inbox.Release(outputPath);
            return null;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            services.Inbox.Release(outputPath);
            Log.Write("merge failed: " + exception.GetType().Name);
            Tell(new SessionNotice(SessionNoticeKind.MergeFailed, Error: (exception as CompressionException)?.Error));
            return null;
        }
        finally
        {
            merging = null;
            Notify();
        }
    }
}
