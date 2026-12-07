using Smallarizo.Core;
using Smallarizo.Imaging;

namespace Smallarizo.Sessions;

public sealed partial class Session
{
    public bool Remove(Guid itemId)
    {
        var item = Item(itemId);
        if (item == null) return false;
        Drop([item]);
        Notify();
        return true;
    }

    public void RemoveAll()
    {
        Abandon(keepChosen: false);
        Notify();
    }

    void Drop(IReadOnlyList<FileItem> leaving, bool keepChosen = false, bool keepSources = false)
    {
        foreach (var item in leaving) items.Remove(item);
        var alive = items.Concat(formatUndo.Values).Concat(pendingReplacements.Values).Select(i => i.Lineage).ToHashSet();
        foreach (var item in leaving)
        {
            if (!alive.Contains(item.Lineage)) savedCopies.Remove(item.Lineage);
        }
        foreach (var item in leaving)
        {
            var replacing = pendingReplacements.Remove(item.Id, out var replaced);
            if (formatUndo.Remove(item.Id, out var undone) && !replacing) files.Release(undone, keepChosen);
            if (replacing) files.Release(replaced!, keepChosen);
            swappedItems.Remove(item.Id);
            var shared = keepSources || items.Any(i => string.Equals(i.SourcePath, item.SourcePath, StringComparison.OrdinalIgnoreCase));
            files.Release(item, keepChosen, dropSource: !shared);
        }
    }

    void Abandon(bool keepChosen)
    {
        Cancel();
        Drop([.. items], keepChosen);
        foreach (var item in formatUndo.Values) files.Release(item);
        formatUndo.Clear();
        swappedItems.Clear();
    }

    IReadOnlyList<string> LiveFiles() => ResultFiles.Live(items.Concat(formatUndo.Values).Concat(pendingReplacements.Values));

    public void Discard(IReadOnlyList<string> sources) =>
        files.Discard(sources.Where(s => !items.Any(i => string.Equals(i.SourcePath, s, StringComparison.OrdinalIgnoreCase))));

    bool Rerun(FileItem item, Func<Job, Job> change)
    {
        if (item.Job is not Job job) return false;
        var next = change(job with { Id = Guid.NewGuid() });
        var replaced = item.Copy();
        RunBatch(token => Run([next], item.Goal, item.Target, token, new Dictionary<Guid, FileItem> { [next.Id] = replaced }, item.Batch));
        return true;
    }

    public bool CanRerunAll => items.Any(i => i.Result != null && i.Job != null);

    public bool RerunAll(Goal goal)
    {
        var finished = items.Where(i => i.Result != null && i.Job != null).ToList();
        if (finished.Count == 0) return false;
        Cancel();
        var jobs = Job.Rebatch([.. finished.Select(i => i.Job!)], goal);
        var replaces = new Dictionary<Guid, FileItem>();
        for (var index = 0; index < jobs.Count; index++) replaces[jobs[index].Id] = finished[index].Copy();
        Drop([.. items.Except(finished)]);
        foreach (var item in formatUndo.Values) files.Release(item);
        items.Clear();
        formatUndo.Clear();
        swappedItems.Clear();
        SessionBatchCount = 1;
        BatchGoal = goal;
        BatchTarget = Target(goal);
        RunBatch(token => Run(jobs, goal, BatchTarget, token, replaces));
        Notify();
        return true;
    }

    public void Unlock(Guid itemId, string password)
    {
        var item = Item(itemId);
        if (item?.Job == null) return;
        items.Remove(item);
        passwords[item.SourcePath] = password;
        Rerun(item, job => job.WithPassword(password));
    }

    public bool CanKeepOriginalFormat(JobResult result) => CodecCapabilities.Formats.CanKeepOriginalFormat(result);

    public void KeepOriginalFormat(Guid itemId)
    {
        var item = Item(itemId);
        if (item?.Job == null) return;
        items.Remove(item);
        Rerun(item, job =>
        {
            formatUndo[job.Id] = item.Copy();
            return job.WithPreference(OutputPreference.KeepOriginal);
        });
        Notify();
    }

    public void UndoKeepOriginal(Guid itemId)
    {
        var index = items.FindIndex(i => i.Id == itemId);
        if (index < 0 || !formatUndo.Remove(itemId, out var previous) || previous.Result is not JobResult result) return;
        var kept = items[index].Copy();
        files.Release(kept);
        var current = CurrentCopy(kept.Lineage);
        var stillSaved = previous.Saved is SavedCopy copy && copy.Path != current?.Path && File.Exists(copy.Path);
        if (!stillSaved) previous.Saved = current;
        items[index] = previous;
        Choose(previous.Id, result, kept, new SaveBatch(), stillSaved ? previous.Saved : null);
        FlushSavings();
        Notify();
    }

    public void SwapQuality(Guid itemId)
    {
        var item = Item(itemId);
        if (item?.Result?.Swapped(geometry) is not JobResult swapped) return;
        var before = item.Copy();
        item.State = JobState.Finished(swapped);
        Choose(item.Id, swapped, before, new SaveBatch());
        FlushSavings();
        if (!swappedItems.Remove(itemId)) swappedItems.Add(itemId);
        Log.Write("quality swapped");
        Notify();
    }

    public long? TotalAfterSwap(FileItem item)
    {
        if (item.Result is not { Alternative: ResultAlternative alternative } result) return null;
        var batchTotal = items.Where(i => i.Batch == item.Batch).Select(i => i.Result).OfType<JobResult>().Sum(r => r.OutputBytes);
        return batchTotal - result.OutputBytes + alternative.OutputBytes;
    }

    public ItemOffers Offers(FileItem item)
    {
        if (item.Result is not JobResult result) return ItemOffers.None;
        var idle = !IsProcessing;
        var converted = result.PassThrough == null && result.OutputKind != result.SourceKind;
        var backTo = idle && formatUndo.TryGetValue(item.Id, out var undo) ? undo.Result : null;
        var swappedBack = swappedItems.Contains(item.Id);
        var swap = idle && result.Alternative is ResultAlternative alternative && (result.OffersBetterQuality || swappedBack) ? alternative : null;
        long? over = swap != null && !swappedBack && TargetLimit(item) is long limit && TotalAfterSwap(item) is long total && total > limit ? limit : null;
        return new ItemOffers(result.Level != null && result.PassThrough == null, idle && converted && CanKeepOriginalFormat(result), backTo, swap,
            swappedBack, over, converted, result.Notes.Contains(ResultNote.WebpWouldBeLarger), TargetLimit(item));
    }

    public CardFacts Card(FileItem item, bool showsDescription) =>
        CardFacts.For(item, Offers(item), mergeInfos.GetValueOrDefault(item.SourcePath), showsDescription);

    public bool CanCopyResults => Results.Count > 0 && !IsProcessing;

    public JobResult? PreviewResult => Results.FirstOrDefault();

    public MergeWarnings MergeWarnings => new(MergeItems.Select(i => i.Result).OfType<JobResult>());

    public long? TargetLimit(FileItem item)
    {
        if (mergeInfos.TryGetValue(item.SourcePath, out var merge)) return merge.Target;
        if (!GoalSpec.For(item.Goal).HasTargetSize) return null;
        return item.Target;
    }

    void PrepareBetterQuality(JobResult result, Goal goal)
    {
        if (goal != Goal.Smallest || result.Alternative != null || result.Level?.SacrificesQuality() != true) return;
        if (Item(result.JobId)?.Job is not Job job) return;
        var better = job with { Id = Guid.NewGuid(), Goal = Goal.Auto, ByteBudget = null };
        var resultId = result.JobId;
        var store = services.Results;
        RunBatch(async token =>
        {
            await foreach (var e in scheduler.Run([better], token, background: true))
            {
                if (e.Kind != JobEventKind.Finished || e.Result is not JobResult found) continue;
                if (found.PassThrough != null || !ResultVerdict.WorthAlternative(result.OriginalBytes, result.OutputBytes, found.OutputBytes)
                    || found.Level is not QualityLevel level)
                {
                    store.Remove(found.OutputPath);
                    continue;
                }
                var alternative = new ResultAlternative(found.OutputPath, found.OutputKind, found.OutputBytes, level);
                Post(() =>
                {
                    if (!Attach(alternative, resultId)) store.Remove(alternative.OutputPath);
                });
            }
        });
    }

    bool Attach(ResultAlternative alternative, Guid resultId)
    {
        var item = items.FirstOrDefault(i => i.Result?.JobId == resultId);
        if (item?.Result is not JobResult current) return false;
        item.State = JobState.Finished(current with { Alternative = alternative });
        Notify();
        return true;
    }
}
