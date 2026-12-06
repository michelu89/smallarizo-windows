using Smallarizo.Core;
using Smallarizo.Storage;

namespace Smallarizo.App;

public sealed partial class AppState
{
    public void Start(IReadOnlyList<string> paths, Goal goal, long? customTarget = null)
    {
        DropLeavingItems();
        Notice = null;
        PendingPaths = [];
        if (Items.Count == 0)
        {
            SkippedCount = 0;
            SkippedNames.Clear();
            SessionBatchCount = 0;
        }
        SessionBatchCount++;
        BatchGoal = goal;
        BatchTarget = goal == Goal.CustomSize && customTarget != null ? customTarget : Target(goal);
        if (pendingMail == true)
        {
            followUpMail = true;
            pendingMail = null;
        }
        RunBatch(token => Process(paths, goal, null, null, token, customTarget));
    }

    void RunBatch(Func<CancellationToken, Task> work)
    {
        var id = Guid.NewGuid();
        var source = new CancellationTokenSource();
        batches[id] = source;
        _ = RunAndForget(id, source, work);
    }

    async Task RunAndForget(Guid id, CancellationTokenSource source, Func<CancellationToken, Task> work)
    {
        try
        {
            await work(source.Token);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Write("batch failed: " + exception.GetType().Name);
        }
        finally
        {
            batches.Remove(id);
            source.Dispose();
        }
    }

    public long? Target(Goal goal) => goal == Goal.CustomSize ? Settings.TargetBytes : goal.TargetBytes();

    public void Cancel()
    {
        foreach (var source in batches.Values) source.Cancel();
    }

    public void Clear()
    {
        Cancel();
        Items.Clear();
        SkippedCount = 0;
        Notify();
    }

    async Task Process(IReadOnlyList<string> paths, Goal goal, string? password, OutputPreference? preference, CancellationToken token, long? customTarget = null)
    {
        var resolved = await Task.Run(() => intake.Resolve(paths));
        var known = Items.Select(i => i.SourcePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var newItems = resolved.Items.Where(i => !known.Contains(i.Path)).ToList();
        SkippedCount += resolved.SkippedUnsupported;
        SkippedNames.AddRange(resolved.SkippedNames);

        var batchBytes = newItems.Sum(i => i.ByteCount);
        if (!await Task.Run(() => DiskSpace.HasRoom(batchBytes)))
        {
            Notice = L.T("Not enough free disk space for these files.");
            FinishBatchIfIdle();
            return;
        }

        var jobs = Job.Batch(newItems, goal, customTarget ?? Settings.TargetBytes, preference ?? Settings.OutputPreference);
        if (password != null) jobs = jobs.Select(j => j.WithPassword(password)).ToList();
        if (jobs.Count == 0)
        {
            if (resolved.SkippedUnsupported > 0) Notice = L.T("Not supported: {0}", Formatting.NameList(resolved.SkippedNames));
            FinishBatchIfIdle();
            return;
        }
        Log.Write($"batch: {jobs.Count} jobs, goal {goal.RawValue()}");
        Items.InsertRange(0, jobs.Select(j => new FileItem(j.Id, j.SourcePath, goal)));
        Notify();
        LoadThumbnails(jobs);

        var finished = new List<JobResult>();
        try
        {
            await foreach (var e in scheduler.Run(jobs, token))
            {
                Apply(e);
                if (e.Kind == JobEventKind.Finished && e.Result is JobResult result)
                {
                    finished.Add(result);
                    PrepareBetterQuality(result, goal);
                    var previous = saveChain;
                    saveChain = SaveAfter(previous, result);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        var ids = jobs.Select(j => j.Id).ToHashSet();
        foreach (var item in Items.Where(i => !i.State.IsTerminal && ids.Contains(i.Id))) item.State = JobState.Cancelled;

        Settings.AddSavings(finished.Sum(r => Math.Max(0, r.OriginalBytes - r.OutputBytes)));
        HistoryStore.Add(finished.Select(r => HistoryEntry.From(r, goal)).ToList());
        ReloadHistory();
        _ = Task.Run(() => Cleanup.EnforceSizeCap());
        Log.Write($"batch finished: {finished.Count} results");
        FinishBatchIfIdle();
        RunFollowUp();
    }

    async Task SaveAfter(Task previous, JobResult result)
    {
        await previous;
        await ApplySaveMode(result, result.JobId);
    }

    void FinishBatchIfIdle()
    {
        Notify();
        if (IsProcessing) return;
        Send(PanelEvent.JobsFinished(Items.Count > 0));
        if (Items.Count > 0) PanelHost?.ResultShown(screenshotBatch ? ScreenshotOfferDuration : IdleTimeout);
        screenshotBatch = false;
    }

    void Apply(JobEvent e)
    {
        switch (e.Kind)
        {
            case JobEventKind.Downloading:
                Update(e.JobId, i => i.State = JobState.Downloading);
                break;
            case JobEventKind.Started:
                Update(e.JobId, i => i.State = JobState.Running(0));
                break;
            case JobEventKind.Pages:
                Update(e.JobId, i => i.Pages = (e.Current, e.Total));
                break;
            case JobEventKind.Progress:
                Update(e.JobId, i =>
                {
                    if (i.State.Status == JobStatus.Running && (e.Fraction - i.State.Fraction >= 0.02 || e.Fraction >= 1)) i.State = JobState.Running(e.Fraction);
                });
                break;
            case JobEventKind.Finished when e.Result is JobResult result:
                Update(result.JobId, i => i.State = JobState.Finished(result));
                break;
            case JobEventKind.Failed:
                Update(e.JobId, i => i.State = JobState.Failed(e.Error ?? CompressionError.EncodingFailed));
                break;
            case JobEventKind.Cancelled:
                Update(e.JobId, i => i.State = JobState.Cancelled);
                break;
        }
    }

    public void Update(Guid id, Action<FileItem> change)
    {
        var item = Item(id);
        if (item == null) return;
        change(item);
        Notify();
    }

    void LoadThumbnails(IEnumerable<Job> jobs)
    {
        foreach (var job in jobs.Where(j => j.IsReadable)) _ = LoadThumbnail(job.Id, job.SourcePath, job.Kind);
    }

    async Task LoadThumbnail(Guid id, string path, ImageKind kind)
    {
        var image = await Thumbnails.Load(path, kind, 160);
        if (image != null) Update(id, i => i.Thumbnail = image);
    }
}
