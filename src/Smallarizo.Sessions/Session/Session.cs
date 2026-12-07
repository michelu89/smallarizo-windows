using Smallarizo.Core;
using Smallarizo.Imaging;
using Smallarizo.Storage;

namespace Smallarizo.Sessions;

public sealed partial class Session
{
    readonly ISessionSettings settings;
    readonly SessionServices services;
    readonly JobScheduler scheduler;
    readonly ImageGeometry geometry = new();
    readonly SynchronizationContext? context;
    readonly List<FileItem> items = [];
    readonly List<string> skippedNames = [];
    readonly Dictionary<Guid, CancellationTokenSource> batches = [];
    readonly HashSet<Guid> leavingItems = [];
    readonly Dictionary<Guid, FileItem> formatUndo = [];
    readonly HashSet<Guid> swappedItems = [];
    readonly Dictionary<Guid, (SavedCopy Copy, long Bytes)> savedCopies = [];
    readonly Dictionary<string, MergeInfo> mergeInfos = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> passwords = new(StringComparer.OrdinalIgnoreCase);
    readonly Lock gate = new();
    readonly ResultFiles files;
    Task saveChain = Task.CompletedTask;
    readonly Dictionary<Guid, FileItem> pendingReplacements = [];
    bool ranJobsSinceIdle;
    int resolving;
    int running;
    TaskCompletionSource settled = Completed();

    public Session(ISessionSettings settings, SessionServices? services = null)
    {
        this.settings = settings;
        this.services = services ?? new SessionServices();
        files = new ResultFiles(this.services.Results, this.services.Inbox);
        context = this.services.Context ?? SynchronizationContext.Current;
        scheduler = CreateScheduler();
    }

    JobScheduler CreateScheduler() => new(
        new EngineRouter(services.Engines()), services.Results, geometry: geometry,
        ensureLocal: services.EnsureLocal, passThrough: services.PassThrough,
        refresh: job => services.Intake.Inspect(job.SourcePath) is IntakeItem item
            ? job with { OriginalBytes = item.ByteCount, PixelCount = item.PixelCount, IsReadable = item.IsReadable, NeedsDownload = false }
            : job);

    public event Action? Changed;

    public event Action<SessionNotice>? Notice;

    public event Action<bool>? Idle;

    public event Action<string>? Saved;

    public event Action<IReadOnlyList<Job>>? JobsAdded;

    public IReadOnlyList<FileItem> Items => items;
    public int SkippedCount { get; private set; }
    public IReadOnlyList<string> SkippedNames => skippedNames;
    public Goal? BatchGoal { get; private set; }
    public long? BatchTarget { get; private set; }
    public int SessionBatchCount { get; private set; }
    public IReadOnlyDictionary<Guid, FileItem> FormatUndo => formatUndo;
    public IReadOnlySet<Guid> SwappedItems => swappedItems;
    public IReadOnlyDictionary<string, MergeInfo> MergeInfos => mergeInfos;
    public IReadOnlyList<HistoryEntry> History { get; private set; } = [];
    public TimeSpan RemovalDelay { get => files.Delay; set => files.Delay = value; }

    public bool HasBatches
    {
        get
        {
            lock (gate) return batches.Count > 0;
        }
    }

    public bool IsProcessing => Volatile.Read(ref resolving) > 0 || Volatile.Read(ref running) > 0 || items.Any(i => !i.State.IsTerminal);
    public IReadOnlyList<JobResult> Results => items.Select(i => i.Result).OfType<JobResult>().ToList();
    public IReadOnlyList<string> ResultPaths => Results.Select(r => r.OutputPath).ToList();
    public int FinishedCount => items.Count(i => i.State.IsTerminal);
    public long TotalOriginalBytes => Results.Sum(r => r.OriginalBytes);
    public long TotalOutputBytes => Results.Sum(r => r.OutputBytes);
    public double SavedFraction => TotalOriginalBytes > 0 ? Math.Max(0, 1 - (double)TotalOutputBytes / TotalOriginalBytes) : 0;
    public ResultDescription? ResultDescription => Core.ResultDescription.Describe(Results, SessionBatchCount == 1 ? BatchTarget : null);
    public Goal LastGoal => BatchGoal ?? Goal.Auto;

    public string? Password(string sourcePath) => passwords.GetValueOrDefault(sourcePath);

    public long? Target(Goal goal) => GoalSpec.For(goal, settings.TargetBytes).TargetBytes;

    public void Start(IReadOnlyList<string> paths, Goal goal, long? customTarget = null)
    {
        DropLeaving();
        if (items.Count == 0)
        {
            SkippedCount = 0;
            skippedNames.Clear();
            SessionBatchCount = 0;
        }
        RunBatch(token => Process(paths, goal, customTarget, token));
    }

    public void Cancel()
    {
        CancelMerge();
        List<CancellationTokenSource> running;
        lock (gate) running = [.. batches.Values];
        foreach (var source in running) source.Cancel();
    }

    public void Clear()
    {
        Abandon(keepChosen: false);
        SkippedCount = 0;
        Notify();
    }

    public void End(bool slideOut)
    {
        Cancel();
        foreach (var (id, undone) in formatUndo)
        {
            if (!pendingReplacements.ContainsKey(id)) files.Release(undone, keepChosen: true);
        }
        var finished = items.Select(i => i.Id).ToList();
        SkippedCount = 0;
        SessionBatchCount = 0;
        passwords.Clear();
        mergeInfos.Clear();
        mergeOrder = [];
        swappedItems.Clear();
        formatUndo.Clear();
        skippedNames.Clear();
        if (!slideOut)
        {
            Drop([.. items], keepChosen: true);
            return;
        }
        leavingItems.UnionWith(finished);
    }

    public void DropLeaving()
    {
        if (leavingItems.Count == 0) return;
        Drop([.. items.Where(i => leavingItems.Contains(i.Id))], keepChosen: true);
        leavingItems.Clear();
        Notify();
    }

    public void AddPreviewItem(FileItem item)
    {
        items.Add(item);
        Notify();
    }

    public async Task WhenSettled()
    {
        Task batchesDone;
        lock (gate) batchesDone = settled.Task;
        await batchesDone;
        await saveChain;
    }

    static TaskCompletionSource Completed()
    {
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.SetResult();
        return source;
    }

    public void ReloadHistory() => _ = ReloadHistoryAsync();

    async Task ReloadHistoryAsync()
    {
        History = await Task.Run(() => services.History.Entries());
        Notify();
    }

    public async Task Flush(TimeSpan limit)
    {
        await Task.WhenAny(saveChain, Task.Delay(limit));
        await Task.WhenAny(files.Flush(), Task.Delay(limit));
        await Task.Run(services.History.Flush);
    }

    public void ClearHistory()
    {
        services.History.RemoveAll();
        History = [];
        Notify();
    }

    void Notify() => Changed?.Invoke();

    void Tell(SessionNotice notice) => Notice?.Invoke(notice);

    FileItem? Item(Guid id) => items.FirstOrDefault(i => i.Id == id);

    void Update(Guid id, Action<FileItem> change)
    {
        var item = Item(id);
        if (item == null) return;
        change(item);
        Notify();
    }

    void Post(Action action)
    {
        if (context != null) context.Post(_ => action(), null);
        else action();
    }
}
