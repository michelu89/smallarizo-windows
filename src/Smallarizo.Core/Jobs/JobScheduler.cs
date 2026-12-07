using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Smallarizo.Core;

public sealed class JobScheduler
{
    readonly EngineRouter router;
    readonly IResultStoring store;
    readonly Func<long> footprint;
    readonly IImageGeometry? geometry;
    readonly Func<Job, CancellationToken, Task>? ensureLocal;
    readonly Func<Job, Job>? refresh;
    readonly IPassThrough passThrough;
    readonly Lock pool = new();
    TaskCompletionSource poolChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
    int runningJobs;
    int activeRuns;
    int foregroundWaiting;
    long memoryInUse;
    long baseline;

    public JobScheduler(
        EngineRouter router, IResultStoring store, int? maxConcurrency = null, long? memoryBudget = null, Func<long>? footprint = null,
        IImageGeometry? geometry = null, Func<Job, CancellationToken, Task>? ensureLocal = null, Func<Job, Job>? refresh = null,
        IPassThrough? passThrough = null)
    {
        this.router = router;
        this.store = store;
        MaxConcurrency = Math.Max(1, maxConcurrency ?? Environment.ProcessorCount);
        MemoryBudget = Math.Max(1, memoryBudget ?? DefaultMemoryBudget);
        this.footprint = footprint ?? CurrentFootprint;
        this.geometry = geometry;
        this.ensureLocal = ensureLocal;
        this.refresh = refresh;
        this.passThrough = passThrough ?? RawPassThrough.Instance;
    }

    public int MaxConcurrency { get; }
    public long MemoryBudget { get; }

    public static long DefaultMemoryBudget
    {
        get
        {
            var physical = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
            if (physical <= 0) physical = 4_000_000_000;
            return Math.Min(physical / 8, 500_000_000);
        }
    }

    public static long CurrentFootprint() => Environment.WorkingSet;

    internal static bool MayStart(long cost, long estimatedInUse, long measuredInUse, long budget) =>
        estimatedInUse + cost <= budget && measuredInUse + cost + cost / 2 <= budget;

    internal const long UnknownPixelCount = 12_000_000;
    public const long MaxDecodedPixels = 100_000_000;

    public static long EstimatedMemory(Job job)
    {
        var pixels = job.PixelCount > 0 ? Math.Min(job.PixelCount, MaxDecodedPixels) : UnknownPixelCount;
        return pixels * 4 * 4;
    }

    public int RunningJobs
    {
        get
        {
            lock (pool) return runningJobs;
        }
    }

    public async IAsyncEnumerable<JobEvent> Run(IReadOnlyList<Job> jobs, [EnumeratorCancellation] CancellationToken cancellation = default,
        bool background = false)
    {
        var channel = Channel.CreateUnbounded<JobEvent>(new UnboundedChannelOptions { SingleReader = true });
        var producer = Task.Run(async () =>
        {
            try
            {
                await ProcessAsync(jobs, channel.Writer, background, cancellation).ConfigureAwait(false);
            }
            finally
            {
                channel.Writer.TryComplete();
            }
        }, CancellationToken.None);
        await foreach (var item in channel.Reader.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
        {
            yield return item;
        }
        await producer.ConfigureAwait(false);
    }

    async Task ProcessAsync(IReadOnlyList<Job> jobs, ChannelWriter<JobEvent> events, bool background, CancellationToken cancellation)
    {
        var running = new List<Task<bool>>();
        var startedCount = 0;
        lock (pool)
        {
            if (activeRuns++ == 0) baseline = footprint();
        }
        try
        {
            foreach (var job in jobs)
            {
                if (running.Any(r => r.IsCompletedSuccessfully && r.Result)) throw new OperationCanceledException();
                var cost = EstimatedMemory(job);
                await Acquire(cost, background, cancellation).ConfigureAwait(false);
                startedCount++;
                var captured = job;
                running.Add(Task.Run(async () =>
                {
                    try
                    {
                        return await ExecuteAsync(captured, events, cancellation).ConfigureAwait(false);
                    }
                    finally
                    {
                        Release(cost);
                    }
                }, CancellationToken.None));
            }
            var outcomes = await Task.WhenAll(running).ConfigureAwait(false);
            if (outcomes.Any(c => c)) throw new OperationCanceledException();
        }
        catch (OperationCanceledException)
        {
            await Task.WhenAll(running).ConfigureAwait(false);
            foreach (var job in jobs.Skip(startedCount))
            {
                events.TryWrite(new JobEvent(JobEventKind.Cancelled, job.Id));
            }
        }
        finally
        {
            lock (pool) activeRuns--;
        }
        events.TryWrite(new JobEvent(JobEventKind.BatchFinished, Guid.Empty));
    }

    async Task Acquire(long cost, bool background, CancellationToken cancellation)
    {
        var counted = false;
        try
        {
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                Task changed;
                lock (pool)
                {
                    var yields = background && foregroundWaiting > 0;
                    if (runningJobs == 0 || (!yields && runningJobs < MaxConcurrency && MayStart(cost, memoryInUse, Math.Max(0, footprint() - baseline), MemoryBudget)))
                    {
                        runningJobs++;
                        memoryInUse += cost;
                        if (counted) foregroundWaiting--;
                        counted = false;
                        return;
                    }
                    if (!background && !counted)
                    {
                        foregroundWaiting++;
                        counted = true;
                    }
                    changed = poolChanged.Task;
                }
                await changed.WaitAsync(cancellation).ConfigureAwait(false);
            }
        }
        finally
        {
            if (counted)
            {
                lock (pool) foregroundWaiting--;
            }
        }
    }

    void Release(long cost)
    {
        TaskCompletionSource signal;
        lock (pool)
        {
            runningJobs--;
            memoryInUse -= cost;
            signal = poolChanged;
            poolChanged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        signal.TrySetResult();
    }

    async Task<bool> ExecuteAsync(Job job, ChannelWriter<JobEvent> events, CancellationToken cancellation)
    {
        try
        {
            cancellation.ThrowIfCancellationRequested();
            if (job.NeedsDownload)
            {
                events.TryWrite(new JobEvent(JobEventKind.Downloading, job.Id));
                try
                {
                    if (ensureLocal != null) await ensureLocal(job, cancellation).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    throw new CompressionException(CompressionError.DownloadFailed);
                }
                if (refresh != null) job = refresh(job);
            }
            events.TryWrite(new JobEvent(JobEventKind.Started, job.Id));
            if (!job.IsReadable) throw new CompressionException(CompressionError.Unreadable);
            var engine = router.Engine(job.Kind) ?? throw new CompressionException(CompressionError.Unsupported);
            var jobId = job.Id;
            var output = await engine.CompressAsync(
                job,
                fraction => events.TryWrite(new JobEvent(JobEventKind.Progress, jobId, Math.Clamp(fraction, 0, 1))),
                (current, total) => events.TryWrite(new JobEvent(JobEventKind.Pages, jobId, Current: current, Total: total)),
                cancellation).ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();

            output = await ResultVerdict.Judge(job, output, passThrough).ConfigureAwait(false);

            string? path = null;
            ResultAlternative? alternative = null;
            try
            {
                path = store.Store(output.Data, job.SourcePath, output.Kind);
                if (output.Alternative is { } better)
                {
                    var betterPath = store.Store(better.Data, job.SourcePath, better.Kind);
                    alternative = new ResultAlternative(betterPath, better.Kind, better.Data.LongLength, better.Level);
                }
            }
            catch
            {
                if (path is not null) store.Remove(path);
                throw new CompressionException(CompressionError.StorageFailed);
            }
            events.TryWrite(new JobEvent(JobEventKind.Finished, job.Id, Result: new JobResult
            {
                JobId = job.Id,
                SourcePath = job.SourcePath,
                OutputPath = path,
                OutputKind = output.Kind,
                OriginalBytes = job.OriginalBytes,
                OutputBytes = output.Data.LongLength,
                PassThrough = output.PassThrough,
                MissedTarget = output.MissedTarget,
                Budget = job.ByteBudget,
                Notes = output.Notes,
                SourceKind = job.Kind,
                SourceLongEdge = job.Kind.IsImage() ? geometry?.LongEdge(job.SourcePath) : null,
                OutputLongEdge = output.Kind.IsImage() ? geometry?.LongEdge(output.Data) : null,
                Level = output.Level,
                Alternative = alternative,
            }));
            return false;
        }
        catch (OperationCanceledException)
        {
            events.TryWrite(new JobEvent(JobEventKind.Cancelled, job.Id));
            return true;
        }
        catch (CompressionException error)
        {
            events.TryWrite(new JobEvent(JobEventKind.Failed, job.Id, Error: error.Error));
            return false;
        }
        catch
        {
            if (cancellation.IsCancellationRequested)
            {
                events.TryWrite(new JobEvent(JobEventKind.Cancelled, job.Id));
                return true;
            }
            events.TryWrite(new JobEvent(JobEventKind.Failed, job.Id, Error: CompressionError.EncodingFailed));
            return false;
        }
    }
}
