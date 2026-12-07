using Smallarizo.Core;

namespace Smallarizo.Sessions;

public sealed partial class Session
{
    void RunBatch(Func<CancellationToken, Task> work)
    {
        var id = Guid.NewGuid();
        var source = new CancellationTokenSource();
        lock (gate)
        {
            batches[id] = source;
            if (settled.Task.IsCompleted) settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        if (context != null && SynchronizationContext.Current != context) context.Post(_ => _ = RunAndForget(id, source, work), null);
        else _ = RunAndForget(id, source, work);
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
            bool last;
            lock (gate)
            {
                batches.Remove(id);
                last = batches.Count == 0;
            }
            source.Dispose();
            if (last) await SettleAfterSaving();
        }
    }

    async Task SettleAfterSaving()
    {
        await saveChain;
        lock (gate)
        {
            if (batches.Count == 0) settled.TrySetResult();
        }
    }

    async Task Process(IReadOnlyList<string> paths, Goal goal, long? customTarget, CancellationToken token)
    {
        DropPlan? plan = null;
        Interlocked.Increment(ref resolving);
        try
        {
            plan = await Prepare(paths, goal, customTarget, token);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            Interlocked.Decrement(ref resolving);
        }
        if (token.IsCancellationRequested)
        {
            Discard(paths);
            plan = null;
        }
        if (plan == null) FinishBatchIfIdle(false);
        else await Run(plan.Jobs, plan.Goal, plan.Target, token);
    }

    IEnumerable<string> BusySources() =>
        items.Where(i => i.State.Status is not (JobStatus.Cancelled or JobStatus.Failed)).Select(i => i.SourcePath);

    async Task<DropPlan?> Prepare(IReadOnlyList<string> paths, Goal goal, long? customTarget, CancellationToken token)
    {
        var resolved = await Task.Run(() => services.Intake.Resolve(paths, token), token);
        SkippedCount += resolved.SkippedUnsupported;
        skippedNames.AddRange(resolved.SkippedNames);
        var plan = IntakePlanner.Plan(resolved, goal, customTarget, settings.TargetBytes, settings.OutputPreference, BusySources().ToList());

        if (!await Task.Run(() => services.HasRoom(plan.NeededBytes)))
        {
            Tell(new SessionNotice(SessionNoticeKind.NotEnoughDiskSpace));
            return null;
        }
        if (plan.Jobs.Count == 0)
        {
            if (resolved.SkippedUnsupported > 0) Tell(new SessionNotice(SessionNoticeKind.Unsupported, FileNames: resolved.SkippedNames));
            return null;
        }
        return plan;
    }

    async Task Run(IReadOnlyList<Job> jobs, Goal goal, long? target, CancellationToken token, IReadOnlyDictionary<Guid, FileItem>? replaces = null,
        Guid? batchId = null)
    {
        bool ranJobs;
        Interlocked.Increment(ref running);
        try
        {
            ranJobs = await RunJobs(jobs, goal, target, token, replaces, batchId);
        }
        finally
        {
            Interlocked.Decrement(ref running);
        }
        FinishBatchIfIdle(ranJobs);
    }

    async Task<bool> RunJobs(IReadOnlyList<Job> jobs, Goal goal, long? target, CancellationToken token, IReadOnlyDictionary<Guid, FileItem>? replaces,
        Guid? batchId)
    {
        Log.Write($"batch: {jobs.Count} jobs, goal {goal.RawValue()}");
        replaces ??= new Dictionary<Guid, FileItem>();
        if (replaces.Count == 0)
        {
            var busy = BusySources().Select(IntakePlanner.Key).ToHashSet();
            jobs = [.. jobs.Where(j => !busy.Contains(IntakePlanner.Key(j.SourcePath)))];
            if (jobs.Count == 0) return false;
            var incoming = jobs.Select(j => IntakePlanner.Key(j.SourcePath)).ToHashSet();
            Drop([.. items.Where(i => incoming.Contains(IntakePlanner.Key(i.SourcePath)))], keepSources: true);
            SessionBatchCount++;
            BatchGoal = goal;
            BatchTarget = target;
        }
        foreach (var (id, previous) in replaces) pendingReplacements[id] = previous;
        var batchKey = batchId ?? Guid.NewGuid();
        items.InsertRange(0, jobs.Select(j => new FileItem(j.Id, j.SourcePath, goal)
        {
            Job = j, Target = target, Lineage = replaces.TryGetValue(j.Id, out var old) ? old.Lineage : j.Id, Batch = batchKey,
        }));
        Notify();
        JobsAdded?.Invoke(jobs);

        var finished = 0;
        var batch = new SaveBatch();
        try
        {
            await foreach (var e in scheduler.Run(jobs, token))
            {
                if (e.Kind == JobEventKind.Finished && e.Result is JobResult orphan && (token.IsCancellationRequested || Item(orphan.JobId) == null))
                {
                    files.Release(new FileItem(orphan.JobId, orphan.SourcePath, goal) { State = JobState.Finished(orphan) });
                    continue;
                }
                Apply(e);
                if (e.Kind == JobEventKind.Finished && e.Result is JobResult result)
                {
                    finished++;
                    PrepareBetterQuality(result, goal);
                    Choose(result.JobId, result, replaces.GetValueOrDefault(result.JobId), batch);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        var ids = jobs.Select(j => j.Id).ToHashSet();
        foreach (var item in items.Where(i => !i.State.IsTerminal && ids.Contains(i.Id))) item.State = JobState.Cancelled;
        foreach (var id in replaces.Keys)
        {
            if (!pendingReplacements.Remove(id, out var previous)) continue;
            if (Item(id) is not FileItem item)
            {
                files.Release(previous);
                continue;
            }
            if (leavingItems.Remove(item.Id))
            {
                formatUndo.Remove(item.Id);
                Drop([item], keepChosen: true);
                files.Release(previous, keepChosen: true);
                continue;
            }
            var undone = formatUndo.Remove(item.Id, out var kept);
            if (item.State.Status is JobStatus.Cancelled or JobStatus.Failed && previous.Result != null)
            {
                var restored = kept ?? previous;
                restored.Saved = CurrentCopy(restored.Lineage) ?? restored.Saved;
                items[items.IndexOf(item)] = restored;
            }
            else
            {
                if (undone) formatUndo[item.Id] = kept!;
                else files.Release(previous);
            }
        }

        FlushSavings();
        saveChain = ReloadHistoryAfter(saveChain);
        var live = LiveFiles();
        _ = Task.Run(() => services.EnforceSizeCap(live));
        Log.Write($"batch finished: {finished} results");
        return true;
    }

    async Task ReloadHistoryAfter(Task previous)
    {
        await previous;
        await ReloadHistoryAsync();
    }

    void FinishBatchIfIdle(bool ranJobs)
    {
        ranJobsSinceIdle |= ranJobs;
        Notify();
        if (IsProcessing) return;
        var ran = ranJobsSinceIdle;
        ranJobsSinceIdle = false;
        Idle?.Invoke(ran);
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
}
