namespace Smallarizo.Sessions.Tests;

public sealed partial class SessionTests
{
    (PanelFlow Flow, List<TimeSpan> Shown) NewFlow(Session session)
    {
        var mail = new MailHandoff(session, mailer, () => null) { FollowUpDelay = TimeSpan.Zero, Limit = 5_000 };
        var flow = new PanelFlow(session, mail);
        var shown = new List<TimeSpan>();
        flow.ResultsShown += shown.Add;
        return (flow, shown);
    }

    [Fact]
    public async Task DropShowsWorkingThenResults()
    {
        var session = NewSession();
        var (flow, shown) = NewFlow(session);

        await RunUntilIdle(session, () =>
        {
            flow.Drop([FakeJpeg("a.jpg")], Goal.Auto);
            Assert.Equal(PanelPhase.Working, flow.Phase);
        });

        Assert.Equal(PanelPhase.Results, flow.Phase);
        Assert.Equal([PanelFlow.IdleTimeout], shown);
    }

    [Fact]
    public async Task ChoosingAGoalRunsThePendingFiles()
    {
        var session = NewSession();
        var (flow, _) = NewFlow(session);
        flow.AskForGoal([FakeJpeg("a.jpg")]);
        Assert.Equal(PanelPhase.ChoosingGoal, flow.Phase);

        await RunUntilIdle(session, () => flow.ChooseGoal(Goal.Smallest));

        Assert.Empty(flow.PendingPaths);
        Assert.Equal(Goal.Smallest, session.Items.Single().Goal);
    }

    [Fact]
    public async Task ClearingHidesThePanel()
    {
        var session = NewSession();
        var (flow, _) = NewFlow(session);
        await RunUntilIdle(session, () => flow.Drop([FakeJpeg("a.jpg")], Goal.Auto));

        flow.Clear();

        Assert.Equal(PanelPhase.Hidden, flow.Phase);
        Assert.Empty(session.Items);
    }

    [Fact]
    public async Task ScreenshotsAloneGetTheShortOffer()
    {
        var session = NewSession();
        var (flow, shown) = NewFlow(session);

        await RunUntilIdle(session, () => flow.Screenshots([FakeJpeg("shot.png")]));

        Assert.Equal([PanelFlow.ScreenshotOfferDuration], shown);
    }

    [Fact]
    public async Task FilesDroppedDuringScreenshotsKeepTheLongTimeout()
    {
        var session = NewSession();
        var (flow, shown) = NewFlow(session);
        flow.Screenshots([FakeJpeg("shot.png")]);

        await RunUntilIdle(session, () => flow.Drop([FakeJpeg("photo.jpg")], Goal.Auto));
        await session.WhenSettled();

        Assert.Equal(PanelFlow.IdleTimeout, shown.Last());
    }

    [Fact]
    public async Task CancellingTheShrinkForMailDoesNotMailTheNextBatch()
    {
        var session = NewSession();
        var (flow, _) = NewFlow(session);
        await RunUntilIdle(session, () => flow.Drop([FakeJpeg("a.jpg")], Goal.Auto));
        await flow.Mail();
        Assert.Equal(PanelPhase.MailOffer, flow.Phase);

        flow.ShrinkForMail();
        flow.Cancel();
        await session.WhenSettled();
        await RunUntilIdle(session, () => flow.Drop([FakeJpeg("b.jpg")], Goal.Auto));
        await session.WhenSettled();

        Assert.Empty(mailer.Calls);
    }

    [Fact]
    public async Task ShrinkForMailComposesAfterTheNewBatch()
    {
        var session = NewSession();
        var (flow, _) = NewFlow(session);
        var steps = new List<MailStep>();
        flow.Mailed += steps.Add;
        await RunUntilIdle(session, () => flow.Drop([FakeJpeg("a.jpg")], Goal.Auto));

        await RunUntilIdle(session, flow.ShrinkForMail);
        await WaitFor(() => mailer.Calls.Count == 1);

        Assert.Equal(PanelPhase.Hidden, flow.Phase);
        Assert.Equal([MailStep.Composed], steps);
    }

    (PanelFlow Flow, string Pasted) FlowWithPastedCopy() => FlowWithPastedCopy(out _);

    (PanelFlow Flow, string Pasted) FlowWithPastedCopy(out Session created)
    {
        var inbox = new InboxArea(Path.Combine(folder, "inbox"));
        var session = Track(new Session(settings, new SessionServices
        {
            Results = new ResultStore(Path.Combine(folder, "results")),
            History = new HistoryStore(Path.Combine(folder, "history.json")),
            Inbox = inbox,
            HasRoom = _ => true,
            EnforceSizeCap = _ => { },
            EnsureLocal = (_, _) => Task.CompletedTask,
            Engines = () => [engine],
            Intake = new FileIntake(new FakeProbe()),
        })
        { RemovalDelay = TimeSpan.Zero });
        created = session;
        var (flow, _) = NewFlow(session);
        var pasted = inbox.Import("pasted.jpg", File.ReadAllBytes(FakeJpeg("source.jpg")))!;
        flow.AskForGoal([pasted]);
        return (flow, pasted);
    }

    [Fact]
    public void LeavingTheGoalChoiceAnyWayDiscardsPastedCopies()
    {
        var (byHotKey, first) = FlowWithPastedCopy();
        byHotKey.HotKey();
        Assert.False(File.Exists(first));
        Assert.Empty(byHotKey.PendingPaths);

        var (byIdle, second) = FlowWithPastedCopy();
        byIdle.IdleElapsed();
        Assert.False(File.Exists(second));

        var (byEscape, third) = FlowWithPastedCopy();
        byEscape.Escape();
        Assert.False(File.Exists(third));
        Assert.Equal(PanelPhase.Hidden, byEscape.Phase);
    }

    [Fact]
    public void DraggingOverTheGoalChoiceKeepsThePastedCopy()
    {
        var (flow, pasted) = FlowWithPastedCopy();
        flow.DragBegan();
        flow.DragEndedWithoutDrop();
        Assert.Equal(PanelPhase.ChoosingGoal, flow.Phase);
        Assert.True(File.Exists(pasted));
    }

    [Fact]
    public async Task EscapeOnTheGoalChoiceLeavesTheRunningBatchAlone()
    {
        var session = NewSession();
        var (flow, _) = NewFlow(session);

        await RunUntilIdle(session, () =>
        {
            flow.Drop([FakeJpeg("a.jpg")], Goal.Auto);
            flow.AskForGoal([FakeJpeg("b.jpg")]);
            flow.Escape();
            Assert.Equal(PanelPhase.Working, flow.Phase);
        });

        Assert.Equal(PanelPhase.Results, flow.Phase);
        Assert.NotNull(session.Items.Single().Result);
    }

    [Fact]
    public async Task AScreenshotWaitsWhileAGoalIsChosen()
    {
        var (flow, pasted) = FlowWithPastedCopy(out var session);

        flow.Screenshots([FakeJpeg("shot.png")]);

        Assert.Equal(PanelPhase.ChoosingGoal, flow.Phase);
        Assert.True(File.Exists(pasted));
        Assert.Single(flow.QueuedScreenshots);

        await RunUntilIdle(session, () => flow.ChooseGoal(Goal.Auto));
        await session.WhenSettled();

        Assert.Empty(flow.QueuedScreenshots);
        Assert.Equal(2, session.Items.Count);
    }

    [Fact]
    public void ChoosingNewFilesDiscardsThePastedCopiesThatWaited()
    {
        var (flow, pasted) = FlowWithPastedCopy();
        var other = FakeJpeg("other.jpg");

        flow.AskForGoal([other]);

        Assert.False(File.Exists(pasted));
        Assert.Equal([other], flow.PendingPaths);
    }
}
