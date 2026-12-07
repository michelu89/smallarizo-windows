using Smallarizo.Core;

namespace Smallarizo.Sessions;

public sealed class PanelFlow
{
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(120);
    public static readonly TimeSpan ScreenshotOfferDuration = TimeSpan.FromSeconds(12);

    readonly PanelMachine machine = new();
    readonly Session session;
    readonly MailHandoff mail;
    List<string> pending = [];
    List<string> queuedScreenshots = [];
    bool screenshotsRunning;
    bool othersRunning;

    public PanelFlow(Session session, MailHandoff mail)
    {
        this.session = session;
        this.mail = mail;
        session.Idle += BatchesFinished;
        machine.Changed += PhaseChanged;
        mail.Step += MailStepped;
    }

    public PanelPhase Phase => machine.Phase;
    public PanelPhase ShownPhase { get; private set; } = PanelPhase.DropZone;
    public bool IsVisible => machine.Phase.IsVisible();
    public IReadOnlyList<string> PendingPaths => pending;

    public bool OnlyAutomaticGoal { get; private set; }

    public event Action? GoalOptionsChanged;

    async Task CheckGoals(List<string> paths)
    {
        var only = await Task.Run(() => GoalOptions.OnlyAutomatic(paths));
        if (!ReferenceEquals(pending, paths) || only == OnlyAutomaticGoal) return;
        OnlyAutomaticGoal = only;
        GoalOptionsChanged?.Invoke();
    }

    public PanelScreen Screen => ShownPhase switch
    {
        PanelPhase.ChoosingGoal => PanelScreen.ChoosingGoal,
        PanelPhase.MergeSetup => PanelScreen.MergeSetup,
        PanelPhase.DropZone => PanelScreen.Drop,
        _ when session.Items.Count == 0 => PanelScreen.Drop,
        PanelPhase.AddingMore => PanelScreen.AddingMore,
        _ => session.IsProcessing ? PanelScreen.Working : PanelScreen.Done,
    };

    public void Escape()
    {
        if (Phase is PanelPhase.ChoosingGoal or PanelPhase.MergeSetup || !session.IsProcessing) Close();
        else Cancel();
    }

    public void Close()
    {
        switch (ShownPhase)
        {
            case PanelPhase.ChoosingGoal:
                CancelGoalChoice();
                break;
            case PanelPhase.MergeSetup:
                CancelMerge();
                break;
            default:
                Hide();
                break;
        }
    }

    public event Action? Showing;

    public event Action<PanelEvent, bool>? Moved;

    public event Action<TimeSpan>? ResultsShown;

    public event Action? Starting;

    public event Action<MailStep>? Mailed;

    public void Drop(IReadOnlyList<string> paths, Goal goal)
    {
        Send(PanelEventKind.Dropped);
        Start(paths, goal, null, false);
    }

    public IReadOnlyList<string> QueuedScreenshots => queuedScreenshots;

    public void Screenshots(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        if (IntakeGate.Decide(Phase, pending.Count > 0, IntakeKind.Screenshots) == IntakeAction.Queue)
        {
            queuedScreenshots = [.. queuedScreenshots, .. paths.Except(queuedScreenshots, StringComparer.OrdinalIgnoreCase)];
            return;
        }
        Send(PanelEventKind.Dropped);
        Start(paths, Goal.Auto, null, true);
    }

    public void Run(IReadOnlyList<string> paths, Goal goal, long? customTarget = null)
    {
        if (paths.Count == 0) return;
        Send(PanelEventKind.GoalChosen);
        Start(paths, goal, customTarget, false);
    }

    public void AskForGoal(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        if (IntakeGate.Decide(Phase, pending.Count > 0, IntakeKind.Choose) == IntakeAction.Replace)
        {
            session.Discard([.. pending.Except(paths, StringComparer.OrdinalIgnoreCase)]);
        }
        pending = paths.ToList();
        OnlyAutomaticGoal = false;
        _ = CheckGoals(pending);
        Send(PanelEventKind.FilesChosen);
    }

    public void ChooseGoal(Goal goal)
    {
        var paths = pending;
        pending = [];
        Run(paths, goal);
    }

    public void CancelGoalChoice() => Send(PanelEventKind.GoalCancelled);

    public void Hide() => Send(PanelEventKind.ClosePressed);

    void PhaseChanged(PanelPhase old, PanelPhase next, PanelEvent e)
    {
        if (next is PanelPhase.ChoosingGoal or PanelPhase.DropZone or PanelPhase.AddingMore) return;
        DropPending();
    }

    void DropPending()
    {
        if (pending.Count == 0) return;
        session.Discard(pending);
        pending = [];
    }

    public void Finish(bool slideOut)
    {
        mail.Forget();
        session.End(slideOut);
        Send(PanelEventKind.ClosePressed);
    }

    public void Cancel()
    {
        mail.Forget();
        session.Cancel();
    }

    public void Clear()
    {
        mail.Forget();
        session.Clear();
        Send(PanelEventKind.AllItemsRemoved);
    }

    public void Remove(Guid itemId)
    {
        if (!session.Remove(itemId)) return;
        if (session.Items.Count == 0) Send(PanelEventKind.AllItemsRemoved);
    }

    public void RemoveAll()
    {
        session.RemoveAll();
        Send(PanelEventKind.AllItemsRemoved);
    }

    public void HotKey() => Send(PanelEvent.HotKey(session.Items.Count > 0));

    public void DragBegan() => Send(session.Items.Count == 0 ? PanelEventKind.DragBegan : PanelEventKind.DragBeganWithResults);

    public void DragEndedWithoutDrop()
    {
        Send(PanelEventKind.DragEndedWithoutDrop);
        if (Phase == PanelPhase.Results) ResultsShown?.Invoke(IdleTimeout);
    }

    public void IdleElapsed() => Send(PanelEventKind.IdleTimeout);

    public void Shared() => Send(PanelEventKind.ShareCompleted);

    public void DraggedOut() => Send(PanelEventKind.DragOutSucceeded);

    public void RequestMerge()
    {
        if (session.PrepareMerge()) Send(PanelEventKind.MergeRequested);
    }

    public void CancelMerge()
    {
        session.CancelMerge();
        Send(PanelEventKind.MergeCancelled);
    }

    public async Task Merge(string fileName)
    {
        if (await session.MergeAsync(fileName) is not var (path, goal)) return;
        if (Phase == PanelPhase.MergeSetup) Run([path], goal);
        else session.Discard([path]);
    }

    public Task Mail() => mail.Request();

    public void ShrinkForMail()
    {
        if (!session.CanRerunAll)
        {
            Send(PanelEventKind.MailOfferDismissed);
            return;
        }
        Send(PanelEventKind.GoalChosen);
        othersRunning = true;
        Starting?.Invoke();
        mail.Shrink();
    }

    public Task ComposeMail()
    {
        Send(PanelEventKind.MailOfferDismissed);
        return mail.Compose();
    }

    public void Send(PanelEvent e)
    {
        var wasVisible = machine.Phase.IsVisible();
        if (!wasVisible && machine.Copy().Handle(e).IsVisible()) Showing?.Invoke();
        var next = machine.Handle(e);
        if (next != PanelPhase.Hidden) ShownPhase = next;
        Moved?.Invoke(e, wasVisible);
        if (queuedScreenshots.Count > 0 && pending.Count == 0 && IntakeGate.Releases(machine.Phase))
        {
            var shots = queuedScreenshots;
            queuedScreenshots = [];
            Screenshots(shots);
        }
    }

    void Start(IReadOnlyList<string> paths, Goal goal, long? customTarget, bool screenshots)
    {
        DropPending();
        if (screenshots) screenshotsRunning = true;
        else othersRunning = true;
        Starting?.Invoke();
        session.Start(paths, goal, customTarget);
    }

    void BatchesFinished(bool ranJobs)
    {
        var onlyScreenshots = screenshotsRunning && !othersRunning;
        screenshotsRunning = false;
        othersRunning = false;
        var hasItems = session.Items.Count > 0;
        Send(PanelEvent.JobsFinished(hasItems));
        if (hasItems) ResultsShown?.Invoke(onlyScreenshots ? ScreenshotOfferDuration : IdleTimeout);
        _ = mail.BatchesFinished(ranJobs);
    }

    void MailStepped(MailStep step)
    {
        if (step == MailStep.OfferShrinking) Send(PanelEvent.MailPressed(true));
        if (step == MailStep.Composed) Send(PanelEventKind.MailCompleted);
        Mailed?.Invoke(step);
    }
}
