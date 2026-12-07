namespace Smallarizo.Core.Tests;

public class SchedulerTests
{
    static List<Job> MakeJobs(int count, long pixels = 1_000) =>
        Enumerable.Range(0, count).Select(i => new Job
        {
            SourcePath = $"C:\\tmp\\{i}.jpg",
            Kind = ImageKind.Jpeg,
            OriginalBytes = 10_000,
            PixelCount = pixels,
            Goal = Goal.Auto,
        }).ToList();

    [Fact]
    public async Task EveryJobFinishesWithinTheConcurrencyLimit()
    {
        var engine = new FakeEngine();
        var store = new MemoryStore();
        var scheduler = new JobScheduler(new EngineRouter([engine]), store, maxConcurrency: 3);
        var finished = 0;
        var sawBatchEnd = false;
        await foreach (var e in scheduler.Run(MakeJobs(12)))
        {
            if (e.Kind == JobEventKind.Finished)
            {
                finished++;
                Assert.True(e.Result!.OutputBytes <= e.Result.OriginalBytes);
            }
            if (e.Kind == JobEventKind.BatchFinished) sawBatchEnd = true;
        }
        Assert.Equal(12, finished);
        Assert.True(sawBatchEnd);
        Assert.InRange(engine.PeakConcurrency, 2, 3);
        Assert.Equal(12, store.Count);
    }

    [Fact]
    public async Task AFailedAlternativeLeavesNoStoredResultBehind()
    {
        var store = new MemoryStore(failAt: 2);
        var scheduler = new JobScheduler(new EngineRouter([new AlternativeEngine()]), store, maxConcurrency: 1);
        var failed = 0;
        await foreach (var e in scheduler.Run(MakeJobs(1)))
            if (e.Kind == JobEventKind.Failed) failed++;
        Assert.Equal(1, failed);
        Assert.Equal(0, store.Count);
    }

    sealed class AlternativeEngine : ICompressionEngine
    {
        public bool Supports(ImageKind kind) => true;

        public Task<CompressionOutput> CompressAsync(Job job, Action<double> progress, Action<int, int> pages, CancellationToken cancellation) =>
            Task.FromResult(new CompressionOutput(new byte[job.OriginalBytes / 4], job.Kind, level: QualityLevel.SlightlyVisible,
                alternative: new QualityAlternative(new byte[job.OriginalBytes / 2], job.Kind, QualityLevel.NoVisibleDifference)));
    }

    [Fact]
    public async Task ParallelRunsShareOneLimit()
    {
        var engine = new FakeEngine(delay: TimeSpan.FromMilliseconds(40));
        var scheduler = new JobScheduler(new EngineRouter([engine]), new MemoryStore(), maxConcurrency: 2);

        static async Task<int> Drain(IAsyncEnumerable<JobEvent> events)
        {
            var finished = 0;
            await foreach (var e in events)
                if (e.Kind == JobEventKind.Finished) finished++;
            return finished;
        }

        var runs = await Task.WhenAll(
            Drain(scheduler.Run(MakeJobs(4))),
            Drain(scheduler.Run(MakeJobs(4))),
            Drain(scheduler.Run(MakeJobs(1), background: true)),
            Drain(scheduler.Run(MakeJobs(1), background: true)));

        Assert.Equal([4, 4, 1, 1], runs);
        Assert.InRange(engine.PeakConcurrency, 1, 2);
        Assert.Equal(0, scheduler.RunningJobs);
    }

    [Fact]
    public async Task MemoryBudgetSerialisesLargeJobs()
    {
        var engine = new FakeEngine();
        var jobs = MakeJobs(4, 1_000_000);
        var cost = JobScheduler.EstimatedMemory(jobs[0]);
        var scheduler = new JobScheduler(new EngineRouter([engine]), new MemoryStore(), maxConcurrency: 8, memoryBudget: cost + cost / 2, footprint: () => 0);
        await foreach (var _ in scheduler.Run(jobs))
        {
        }
        Assert.Equal(1, engine.PeakConcurrency);
    }

    [Fact]
    public async Task CancellingStopsRemainingJobs()
    {
        var engine = new FakeEngine(delay: TimeSpan.FromSeconds(5));
        var scheduler = new JobScheduler(new EngineRouter([engine]), new MemoryStore(), maxConcurrency: 2);
        using var source = new CancellationTokenSource(150);
        int cancelled = 0, finished = 0;
        await foreach (var e in scheduler.Run(MakeJobs(6), source.Token))
        {
            if (e.Kind == JobEventKind.Cancelled) cancelled++;
            if (e.Kind == JobEventKind.Finished) finished++;
        }
        Assert.Equal(0, finished);
        Assert.Equal(6, cancelled);
    }

    [Fact]
    public async Task UnsupportedKindsFailWithoutStoppingTheBatch()
    {
        var scheduler = new JobScheduler(new EngineRouter([new FakeEngine(new HashSet<ImageKind> { ImageKind.Png })]), new MemoryStore());
        var failures = 0;
        await foreach (var e in scheduler.Run(MakeJobs(3)))
        {
            if (e.Kind == JobEventKind.Failed)
            {
                Assert.Equal(CompressionError.Unsupported, e.Error);
                failures++;
            }
        }
        Assert.Equal(3, failures);
    }

    [Fact]
    public void MemoryGate()
    {
        Assert.True(JobScheduler.MayStart(100, 200, 200, 500));
        Assert.False(JobScheduler.MayStart(200, 350, 100, 500));
        Assert.False(JobScheduler.MayStart(200, 100, 250, 500));
        Assert.True(JobScheduler.MayStart(200, 100, 150, 500));
        Assert.True(JobScheduler.DefaultMemoryBudget <= 500_000_000);
    }

    [Fact]
    public async Task WaitsForMeasuredMemoryAndStillFinishes()
    {
        var calls = 0;
        var engine = new FakeEngine();
        var scheduler = new JobScheduler(new EngineRouter([engine]), new MemoryStore(), maxConcurrency: 4, memoryBudget: 10_000_000,
            footprint: () => Interlocked.Increment(ref calls) == 1 ? 0 : 50_000_000);
        var finished = 0;
        await foreach (var e in scheduler.Run(MakeJobs(4, 1000)))
        {
            if (e.Kind == JobEventKind.Finished) finished++;
        }
        Assert.Equal(4, finished);
        Assert.True(calls > 1);
        Assert.Equal(1, engine.PeakConcurrency);
    }
}
