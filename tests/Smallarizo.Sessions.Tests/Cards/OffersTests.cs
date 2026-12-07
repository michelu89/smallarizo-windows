namespace Smallarizo.Sessions.Tests;

public sealed partial class SessionTests
{
    [Fact]
    public async Task VisibleLossOffersTheBetterVersion()
    {
        engine.TinyLevel = QualityLevel.SlightlyVisible;
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Smallest));
        await WaitFor(() => session.Results.Single().Alternative != null);
        var item = session.Items.Single();

        var offers = session.Offers(item);

        Assert.Equal(item.Result!.Alternative, offers.Swap);
        Assert.False(offers.SwapIsBack);
        Assert.Null(offers.BackTo);

        session.SwapQuality(item.Id);
        Assert.True(session.Offers(item).SwapIsBack);
    }

    [Fact]
    public async Task SwapTotalOnlyCountsTheItemsOwnBatch()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("first.jpg")], Goal.Auto));
        engine.TinyLevel = QualityLevel.SlightlyVisible;
        await RunUntilIdle(session, () => session.Start([FakeJpeg("b.jpg")], Goal.Smallest));
        await WaitFor(() => session.Items.Any(i => i.Result?.Alternative != null));
        var item = session.Items.Single(i => i.Result?.Alternative != null);

        Assert.Equal(item.Result!.Alternative!.OutputBytes, session.TotalAfterSwap(item));
    }

    [Fact]
    public void UnfinishedItemsOfferNothing()
    {
        var session = NewSession();
        var item = new FileItem(Guid.NewGuid(), FakeJpeg("a.jpg"), Goal.Auto);
        session.AddPreviewItem(item);

        Assert.Same(ItemOffers.None, session.Offers(item));
    }

    [Fact]
    public async Task ScreenFollowsTheFlow()
    {
        var session = NewSession();
        var (flow, _) = NewFlow(session);
        Assert.Equal(PanelScreen.Drop, flow.Screen);

        flow.AskForGoal([FakeJpeg("a.jpg")]);
        Assert.Equal(PanelScreen.ChoosingGoal, flow.Screen);

        flow.Escape();
        Assert.Equal(PanelPhase.Hidden, flow.Phase);

        await RunUntilIdle(session, () => flow.Drop([FakeJpeg("b.jpg")], Goal.Auto));
        Assert.Equal(PanelScreen.Done, flow.Screen);
    }

    [Fact]
    public async Task ASecondDropStillBeingReadKeepsTheSessionBusy()
    {
        using var gate = new ManualResetEventSlim();
        var calls = 0;
        var session = NewSession(hasRoom: _ => Interlocked.Increment(ref calls) == 1 || gate.Wait(TimeSpan.FromSeconds(10)));
        var idles = 0;
        session.Idle += _ => Interlocked.Increment(ref idles);

        session.Start([FakeJpeg("a.jpg")], Goal.Auto);
        session.Start([FakeJpeg("b.jpg")], Goal.Auto);
        await WaitFor(() => session.Items.Count == 1 && session.Items[0].State.IsTerminal && Volatile.Read(ref calls) == 2);
        await Task.Delay(100);

        Assert.True(session.IsProcessing);
        Assert.Equal(0, idles);

        gate.Set();
        await session.WhenSettled();
        Assert.Equal(1, idles);
    }

    [Fact]
    public async Task AnEmptyDropFinishingLastStillReportsTheJobsThatRan()
    {
        using var gate = new ManualResetEventSlim();
        var calls = 0;
        var session = NewSession(hasRoom: _ => Interlocked.Increment(ref calls) == 1 || !gate.Wait(TimeSpan.FromSeconds(10)));
        var reported = new List<bool>();
        session.Idle += ran => { lock (reported) reported.Add(ran); };

        session.Start([FakeJpeg("a.jpg")], Goal.Auto);
        session.Start([FakeJpeg("b.jpg")], Goal.Auto);
        await WaitFor(() => session.Items.Count == 1 && session.Items[0].State.IsTerminal && Volatile.Read(ref calls) == 2);
        gate.Set();
        await session.WhenSettled();

        Assert.Equal([true], reported);
    }

    [Fact]
    public async Task ClearingWhileADropIsReadAddsNothing()
    {
        using var gate = new ManualResetEventSlim();
        var reading = 0;
        var session = NewSession(hasRoom: _ =>
        {
            Interlocked.Increment(ref reading);
            return gate.Wait(TimeSpan.FromSeconds(10));
        });

        session.Start([FakeJpeg("a.jpg")], Goal.Auto);
        await WaitFor(() => Volatile.Read(ref reading) == 1);
        session.Clear();
        gate.Set();
        await session.WhenSettled();

        Assert.Empty(session.Items);
        Assert.Equal(0, session.SessionBatchCount);
    }

    [Fact]
    public void ACancelledIntakeStops()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => new FileIntake(new FakeProbe()).Resolve([FakeJpeg("a.jpg")], source.Token));
    }

    [Fact]
    public void MergeWarningsCountSignedEncryptedAndAnimated()
    {
        JobResult Result(PassThroughReason? reason, params ResultNote[] notes) => new()
        {
            JobId = Guid.NewGuid(), SourcePath = "a", OutputPath = "b", SourceKind = ImageKind.Pdf, OutputKind = ImageKind.Pdf,
            OriginalBytes = 10, OutputBytes = 10, PassThrough = reason, Notes = new HashSet<ResultNote>(notes),
        };

        var warnings = new MergeWarnings([Result(PassThroughReason.SignedPdf), Result(null, ResultNote.StillEncrypted), Result(PassThroughReason.Animated), Result(null)]);

        Assert.Equal((1, 1, 1), (warnings.Signed, warnings.Encrypted, warnings.Animated));
    }

    [Fact]
    public async Task CopyingNeedsFinishedResults()
    {
        var session = NewSession();
        Assert.False(session.CanCopyResults);
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Auto));

        Assert.True(session.CanCopyResults);
        Assert.Same(session.Results[0], session.PreviewResult);
    }
}
