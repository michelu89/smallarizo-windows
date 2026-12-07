using Microsoft.UI.Xaml.Media;
using Smallarizo.Core;
using Smallarizo.Storage;

namespace Smallarizo.App;

public sealed partial class AppState
{
    public static readonly TimeSpan IdleTimeout = PanelFlow.IdleTimeout;
    public static readonly TimeSpan SlideOutDuration = TimeSpan.FromMilliseconds(500);

    readonly DropHover dropHover = new();
    readonly Session session;
    readonly PanelFlow flow;
    readonly ThumbnailCache<ImageSource> thumbnails = new((path, kind) => Thumbnails.Load(path, kind, 160));
    bool notifyQueued;

    public AppState(AppSettings settings, HistoryStore? history = null)
    {
        Settings = settings;
        session = new Session(settings, new SessionServices
        {
            ChooseOutputFolder = () => FilePickers.ChooseFolder(OwnerWindow),
            SaveSuffix = () => OriginalWriter.Suffix(L.Language),
            History = history ?? new HistoryStore(),
            Inbox = Inbox,
        });
        session.Changed += () =>
        {
            if (!session.HasBatches) ForgetThumbnails();
            Notify();
        };
        session.Idle += _ => ForgetThumbnails();
        thumbnails.Loaded += Notify;
        session.Notice += notice =>
        {
            Notice = Texts.Notice(notice);
            Notify();
        };
        session.Saved += path => ScreenshotWatcher?.NoteOwnOutput(path);
        session.JobsAdded += LoadThumbnails;
        var mail = new MailHandoff(session, new MapiMailComposer(() => OwnerWindow), () => Settings.TrimmedRecipient);
        flow = new PanelFlow(session, mail);
        flow.Showing += () => PanelHost?.PrepareForShow();
        flow.GoalOptionsChanged += Notify;
        flow.Moved += Moved;
        flow.ResultsShown += timeout => PanelHost?.ResultShown(timeout);
        flow.Starting += () => Notice = null;
        flow.Mailed += MailStepped;
    }

    public AppSettings Settings { get; }
    public IPanelHost? PanelHost { get; set; }
    public ScreenshotWatcher? ScreenshotWatcher { get; set; }

    public IReadOnlyList<FileItem> Items => session.Items;
    public int SkippedCount => session.SkippedCount;
    public IReadOnlyList<string> SkippedNames => session.SkippedNames;
    public IReadOnlyDictionary<Guid, FileItem> FormatUndo => session.FormatUndo;
    public IReadOnlySet<Guid> SwappedItems => session.SwappedItems;
    public IReadOnlyDictionary<string, MergeInfo> MergeInfos => session.MergeInfos;
    public Goal? BatchGoal => session.BatchGoal;
    public int SessionBatchCount => session.SessionBatchCount;
    public IReadOnlyList<HistoryEntry> History => session.History;
    public TimeSpan RemovalDelay { get => session.RemovalDelay; set => session.RemovalDelay = value; }

    public string? DragConversionHint { get; private set; }
    public bool RejectsDrag { get; private set; }
    public int DropCount { get; private set; }
    public PanelPhase Phase => flow.Phase;
    public PanelPhase ShownPhase => flow.ShownPhase;
    public Goal? HoveredGoal => dropHover.Current;
    public bool IsPanelPresented => flow.IsVisible;
    public IReadOnlyList<string> PendingPaths => flow.PendingPaths;
    public bool OnlyAutomaticGoal => flow.OnlyAutomaticGoal;
    public bool CanCopyResults => session.CanCopyResults;
    public JobResult? PreviewResult => session.PreviewResult;
    public bool MailOffer => flow.Phase == PanelPhase.MailOffer;
    public string? Notice { get; set; }

    public event Action? Changed;
    public event Action? HoverChanged;
    public event Action<JobResult, bool>? ComparisonRequested;
    public event Action<bool>? RejectionChanged;
    public event Action<string>? Announce;

    public static InboxArea Inbox { get; } = new();

    nint OwnerWindow => PanelHost?.WindowHandle ?? 0;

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

    public void Send(PanelEvent e) => flow.Send(e);

    void Moved(PanelEvent e, bool wasVisible)
    {
        if (e.Kind is PanelEventKind.Dropped or PanelEventKind.DragEndedWithoutDrop or PanelEventKind.GoalChosen)
        {
            dropHover.Reset();
            HoverChanged?.Invoke();
        }
        Notify();
        PanelHost?.Sync(flow.IsVisible, wasVisible);
    }

    public ImageSource? Thumbnail(FileItem item) => thumbnails.Get(item);

    public Task WhenSettled() => session.WhenSettled();

    public void AddPreviewItem(FileItem item, ImageSource? thumbnail = null)
    {
        if (thumbnail != null) thumbnails.Put(item, thumbnail);
        session.AddPreviewItem(item);
    }

    public bool IsProcessing => session.IsProcessing;
    public IReadOnlyList<JobResult> Results => session.Results;
    public IReadOnlyList<string> ResultPaths => session.ResultPaths;
    public int FinishedCount => session.FinishedCount;
    public long TotalOriginalBytes => session.TotalOriginalBytes;
    public long TotalOutputBytes => session.TotalOutputBytes;
    public double SavedFraction => session.SavedFraction;
    public ResultDescription? ResultDescription => session.ResultDescription;
    public Goal LastGoal => session.LastGoal;
}
