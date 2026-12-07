namespace Smallarizo.Sessions.Tests;

public sealed partial class SessionTests
{
    (ResultFiles Files, string Inbox) NewFiles()
    {
        var inbox = Path.Combine(folder, "inbox");
        return (new ResultFiles(new ResultStore(Path.Combine(folder, "results")), new InboxArea(inbox)) { Delay = TimeSpan.Zero }, inbox);
    }

    string Stored(string name)
    {
        var path = Path.Combine(folder, "results", Guid.NewGuid().ToString(), name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [1, 2, 3]);
        return path;
    }

    static FileItem Finished(string source, string output, string? alternative = null) => new(Guid.NewGuid(), source, Goal.Auto)
    {
        State = JobState.Finished(new JobResult
        {
            JobId = Guid.NewGuid(),
            SourcePath = source,
            OutputPath = output,
            SourceKind = ImageKind.Jpeg,
            OutputKind = ImageKind.Jpeg,
            OriginalBytes = 10,
            OutputBytes = 3,
            Alternative = alternative == null ? null : new ResultAlternative(alternative, ImageKind.Jpeg, 5, QualityLevel.NoVisibleDifference),
        }),
    };

    [Fact]
    public async Task KeepingTheChosenResultOnlyDropsTheAlternative()
    {
        var (files, _) = NewFiles();
        var chosen = Stored("a.jpg");
        var alternative = Stored("a-better.jpg");

        files.Release(Finished(FakeJpeg("a.jpg"), chosen, alternative), keepChosen: true);

        await WaitFor(() => !File.Exists(alternative));
        Assert.True(File.Exists(chosen));
    }

    [Fact]
    public async Task DroppingTheSourceRemovesItsInboxFolder()
    {
        var (files, inbox) = NewFiles();
        var pasted = Path.Combine(inbox, Guid.NewGuid().ToString(), "pasted.png");
        Directory.CreateDirectory(Path.GetDirectoryName(pasted)!);
        File.WriteAllBytes(pasted, [1]);
        var own = FakeJpeg("own.jpg");

        files.Release(Finished(pasted, Stored("p.png")), dropSource: true);
        files.Release(Finished(own, Stored("o.jpg")), dropSource: true);

        await WaitFor(() => !Directory.Exists(Path.GetDirectoryName(pasted)));
        Assert.True(File.Exists(own));
    }

    [Fact]
    public async Task FlushingReleasesWaitingFilesAtOnce()
    {
        var (files, inbox) = NewFiles();
        files.Delay = TimeSpan.FromHours(1);
        var pasted = Path.Combine(inbox, Guid.NewGuid().ToString(), "pasted.png");
        Directory.CreateDirectory(Path.GetDirectoryName(pasted)!);
        File.WriteAllBytes(pasted, [1]);
        var stored = Stored("p.png");

        files.Release(Finished(pasted, stored), dropSource: true);
        await files.Flush().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(File.Exists(pasted));
        Assert.False(File.Exists(stored));
    }

    [Fact]
    public void LiveFilesIncludeTheSources()
    {
        var item = Finished(@"C:\in\a.jpg", @"C:\out\a.jpg", @"C:\out\b.jpg");

        Assert.Equal([@"C:\out\a.jpg", @"C:\out\b.jpg", @"C:\in\a.jpg"], ResultFiles.Live([item]));
    }

    [Fact]
    public void CancellingTheGoalChoiceDeletesThePastedCopy()
    {
        var inbox = Path.Combine(folder, "inbox");
        var pasted = Path.Combine(inbox, Guid.NewGuid().ToString(), "pasted.png");
        Directory.CreateDirectory(Path.GetDirectoryName(pasted)!);
        File.WriteAllBytes(pasted, [1]);
        var session = new Session(settings, new SessionServices { Inbox = new InboxArea(inbox), Results = new ResultStore(Path.Combine(folder, "results")) });
        var (flow, _) = NewFlow(session);

        flow.AskForGoal([pasted]);
        flow.CancelGoalChoice();

        Assert.False(File.Exists(pasted));
    }

    [Fact]
    public async Task AFailedKeepFormatBringsTheOldResultBack()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Auto));
        var first = session.Items.Single();
        engine.Fail = true;

        await RunUntilIdle(session, () => session.KeepOriginalFormat(first.Id));

        Assert.Equal(JobStatus.Finished, session.Items.Single().State.Status);
        Assert.Equal(first.Result!.OutputPath, session.Items.Single().Result!.OutputPath);
    }

    [Fact]
    public async Task TheSameFileDroppedTwiceQuicklyRunsOnce()
    {
        var session = NewSession();
        var path = FakeJpeg("a.jpg");

        session.Start([path], Goal.Auto);
        session.Start([path], Goal.Auto);
        await session.WhenSettled();

        Assert.Single(session.Items);
    }

    [Fact]
    public void ManyHistoryAddsEndUpOnDiskAfterFlush()
    {
        var store = new HistoryStore(Path.Combine(folder, "many.json"));
        var output = FakeJpeg("out.jpg");
        for (var i = 0; i < 50; i++)
        {
            store.Add([HistoryEntry.From(new JobResult
            {
                JobId = Guid.NewGuid(), SourcePath = output, OutputPath = output, SourceKind = ImageKind.Jpeg, OutputKind = ImageKind.Jpeg,
                OriginalBytes = 10, OutputBytes = 5,
            }, Goal.Auto)]);
        }

        store.Flush();

        Assert.Equal(50, new HistoryStore(store.FilePath).Entries().Count);
    }

    [Fact]
    public async Task ReleasingOnePastedFileKeepsItsNeighbours()
    {
        var (files, inbox) = NewFiles();
        var shared = Path.Combine(inbox, Guid.NewGuid().ToString());
        Directory.CreateDirectory(shared);
        var first = Path.Combine(shared, "a.png");
        var second = Path.Combine(shared, "b.png");
        File.WriteAllBytes(first, [1]);
        File.WriteAllBytes(second, [2]);

        files.Release(Finished(first, Stored("a.png")), dropSource: true);

        await WaitFor(() => !File.Exists(first));
        Assert.True(File.Exists(second));
        files.Discard([second]);
        Assert.False(Directory.Exists(shared));
    }

    [Fact]
    public async Task DroppingAgainAfterCancelRunsTheFileAgain()
    {
        var session = NewSession();
        var path = FakeJpeg("a.jpg");
        engine.Delay = TimeSpan.FromSeconds(5);
        await RunUntilIdle(session, () =>
        {
            session.Start([path], Goal.Auto);
            session.Cancel();
        });
        engine.Delay = TimeSpan.Zero;

        await RunUntilIdle(session, () => session.Start([path], Goal.Auto));

        Assert.Equal(JobStatus.Finished, Assert.Single(session.Items).State.Status);
    }

    [Fact]
    public async Task AnAllDuplicateDropDoesNotCountAsABatch()
    {
        var session = NewSession();
        var path = FakeJpeg("a.jpg");
        await RunUntilIdle(session, () => session.Start([path], Goal.Email5MB));

        await RunUntilIdle(session, () => session.Start([path], Goal.Smallest));

        Assert.Equal(1, session.SessionBatchCount);
        Assert.Equal(Goal.Email5MB, session.LastGoal);
    }
}
