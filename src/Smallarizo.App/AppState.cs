using Smallarizo.Core;
using Smallarizo.Imaging;
using Smallarizo.Imaging.Svg;
using Smallarizo.Pdf;
using Smallarizo.Storage;

namespace Smallarizo.App;

public sealed partial class AppState
{
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(120);
    public static readonly TimeSpan ScreenshotOfferDuration = TimeSpan.FromSeconds(12);
    public static readonly TimeSpan SlideOutDuration = TimeSpan.FromMilliseconds(500);

    readonly PanelMachine panel = new();
    readonly DropHover dropHover = new();
    readonly ResultStore resultStore = new();
    readonly JobScheduler scheduler;
    readonly JobScheduler alternativeScheduler;
    readonly FileIntake intake;
    readonly ImageGeometry geometry = new();
    readonly Dictionary<Guid, CancellationTokenSource> batches = [];
    readonly HashSet<Guid> leavingItems = [];
    Task saveChain = Task.CompletedTask;
    bool screenshotBatch;
    bool notifyQueued;
    bool? pendingMail;
    bool followUpMail;

    public AppState(AppSettings settings)
    {
        Settings = settings;
        intake = new FileIntake(new ImageProbe(PdfPreflight.IsReadable));
        scheduler = CreateScheduler();
        alternativeScheduler = CreateScheduler();
    }

    JobScheduler CreateScheduler() => new(
        new EngineRouter(new ICompressionEngine[] { new ImageEngine(), new PdfEngine(), new SvgEngine() }), resultStore, geometry: geometry,
        ensureLocal: (job, token) => CloudFiles.EnsureLocalAsync(job.SourcePath, null, token),
        refresh: job => intake.Inspect(job.SourcePath) is IntakeItem item
            ? job with { OriginalBytes = item.ByteCount, PixelCount = item.PixelCount, IsReadable = item.IsReadable, NeedsDownload = false }
            : job);

    public AppSettings Settings { get; }
    public IPanelHost? PanelHost { get; set; }
    public HistoryStore HistoryStore { get; } = new();
    public ScreenshotWatcher? ScreenshotWatcher { get; set; }

    public List<FileItem> Items { get; } = [];
    public int SkippedCount { get; private set; }
    public List<string> SkippedNames { get; } = [];
    public Dictionary<string, FileItem> FormatUndo { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? DragConversionHint { get; private set; }
    public bool RejectsDrag { get; private set; }
    public int DropCount { get; private set; }
    public PanelPhase Phase => panel.Phase;
    public PanelPhase ShownPhase { get; private set; } = PanelPhase.DropZone;
    public Goal? HoveredGoal => dropHover.Current;
    public HashSet<Guid> SwappedItems { get; } = [];
    public HashSet<string> PastedSources { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool IsPanelPresented => panel.Phase.IsVisible();
    public List<string> PendingPaths { get; private set; } = [];
    public Goal? BatchGoal { get; private set; }
    public long? BatchTarget { get; private set; }
    public int SessionBatchCount { get; private set; }
    public bool MailOffer => panel.Phase == PanelPhase.MailOffer;
    public string? Notice { get; set; }
    public List<HistoryEntry> History { get; private set; } = [];
    public List<Guid> MergeOrder { get; private set; } = [];
    public bool MergeFitsSize { get; set; }
    public bool IsMerging { get; private set; }
    public Dictionary<string, MergeInfo> MergeInfos { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> SessionPasswords { get; } = new(StringComparer.OrdinalIgnoreCase);
    public TimeSpan RemovalDelay { get; set; } = TimeSpan.FromSeconds(60);

    public event Action? Changed;
    public event Action? HoverChanged;
    public event Action? ShareRequested;
    public event Action<JobResult, bool>? ComparisonRequested;
    public event Action<bool>? RejectionChanged;
    public event Action<string>? Announce;

    public static string InboxRoot => Path.Combine(AppFolders.Temp, "Inbox");

    public static string NewInboxFolder() => Path.Combine(InboxRoot, Guid.NewGuid().ToString());

    nint OwnerWindow => PanelHost?.WindowHandle ?? 0;

    FileItem? Item(Guid id) => Items.FirstOrDefault(i => i.Id == id);

    static List<string> ExistingPaths(IEnumerable<string> paths) => paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();

    void ShowNotice(string message)
    {
        Notice = message;
        Notify();
    }

    public void Notify()
    {
        if (notifyQueued) return;
        notifyQueued = true;
        var context = SynchronizationContext.Current;
        if (context == null)
        {
            notifyQueued = false;
            Changed?.Invoke();
            return;
        }
        context.Post(_ =>
        {
            notifyQueued = false;
            Changed?.Invoke();
        }, null);
    }

    public void Send(PanelEvent e)
    {
        var wasVisible = panel.Phase.IsVisible();
        var preview = panel.Copy();
        if (!wasVisible && preview.Handle(e).IsVisible()) PanelHost?.PrepareForShow();
        var next = panel.Handle(e);
        if (next != PanelPhase.Hidden) ShownPhase = next;
        if (e.Kind is PanelEventKind.Dropped or PanelEventKind.DragEndedWithoutDrop or PanelEventKind.GoalChosen)
        {
            dropHover.Reset();
            HoverChanged?.Invoke();
        }
        Notify();
        PanelHost?.Sync(panel.Phase.IsVisible(), wasVisible);
    }

    public bool IsProcessing => Items.Any(i => !i.State.IsTerminal);
    public List<JobResult> Results => Items.Select(i => i.Result).OfType<JobResult>().ToList();
    public List<string> ResultPaths => Results.Select(r => r.OutputPath).ToList();
    public int FinishedCount => Items.Count(i => i.State.IsTerminal);
    public long TotalOriginalBytes => Results.Sum(r => r.OriginalBytes);
    public long TotalOutputBytes => Results.Sum(r => r.OutputBytes);

    public double SavedFraction => TotalOriginalBytes > 0 ? Math.Max(0, 1 - (double)TotalOutputBytes / TotalOriginalBytes) : 0;

    public ResultDescription? ResultDescription => Core.ResultDescription.Describe(Results, SessionBatchCount == 1 ? BatchTarget : null);

    public Goal LastGoal => BatchGoal ?? Goal.Auto;
}
