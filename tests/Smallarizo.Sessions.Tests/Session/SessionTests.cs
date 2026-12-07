using Smallarizo.Imaging.Tests;
using Smallarizo.Pdf;

namespace Smallarizo.Sessions.Tests;

public sealed partial class SessionTests : IAsyncLifetime
{
    readonly string folder = Path.Combine(Path.GetTempPath(), "smz-session-tests", Guid.NewGuid().ToString());
    readonly TestSettings settings = new();
    readonly FakeEngine engine = new();
    readonly List<SessionNotice> notices = [];
    readonly List<Session> sessions = [];

    public SessionTests() => Directory.CreateDirectory(folder);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await Task.WhenAll(sessions.Select(s => s.Flush(TimeSpan.FromSeconds(10))));
        try
        {
            Directory.Delete(folder, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    Session NewSession(Func<long, bool>? hasRoom = null, Func<Task<string?>>? chooseFolder = null, bool realEngines = false, bool realWriter = false,
        Func<IReadOnlyList<MergeSource>, string, CancellationToken, MergeResult>? merge = null)
    {
        var services = new SessionServices
        {
            Results = new ResultStore(Path.Combine(folder, "results")),
            History = new HistoryStore(Path.Combine(folder, "history.json")),
            HasRoom = hasRoom ?? (_ => true),
            ChooseOutputFolder = chooseFolder ?? (() => Task.FromResult<string?>(null)),
            SaveSuffix = () => "-small",
            EnforceSizeCap = _ => { },
            EnsureLocal = (_, _) => Task.CompletedTask,
            Inbox = new InboxArea(Path.Combine(folder, "inbox")),
            Merge = merge ?? PdfMerger.Merge,
        };
        if (!realEngines)
        {
            services = services with
            {
                Engines = () => [engine],
                Intake = new FileIntake(new FakeProbe()),
            };
            if (!realWriter) services = services with { SaveNextToOriginal = (result, _, suffix) => failSaves ? throw new IOException("full") : CopyBeside(result, suffix) };
        }
        var session = Track(new Session(settings, services) { RemovalDelay = TimeSpan.Zero });
        session.Notice += n => { lock (notices) notices.Add(n); };
        return session;
    }

    Session Track(Session session)
    {
        sessions.Add(session);
        return session;
    }

    static string CopyBeside(JobResult result, string suffix)
    {
        var folder = Path.GetDirectoryName(result.SourcePath)!;
        var stem = Path.GetFileNameWithoutExtension(result.SourcePath) + suffix;
        var extension = Path.GetExtension(result.OutputPath);
        var target = Path.Combine(folder, stem + extension);
        for (var n = 2; File.Exists(target); n++) target = Path.Combine(folder, $"{stem} {n}{extension}");
        File.Copy(result.OutputPath, target);
        return target;
    }

    string FakeJpeg(string name)
    {
        var path = Path.Combine(folder, name);
        var data = new byte[20_000];
        new Random(name.Length).NextBytes(data);
        data[0] = 0xFF;
        data[1] = 0xD8;
        data[2] = 0xFF;
        data[3] = 0xE0;
        File.WriteAllBytes(path, data);
        return path;
    }

    static async Task<bool> RunUntilIdle(Session session, Action start)
    {
        var idle = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnIdle(bool ran) => idle.TrySetResult(ran);
        session.Idle += OnIdle;
        start();
        var finished = await Task.WhenAny(idle.Task, Task.Delay(TimeSpan.FromSeconds(60)));
        session.Idle -= OnIdle;
        Assert.True(finished == idle.Task, "the session did not become idle");
        return await idle.Task;
    }

    [Fact]
    public async Task StartShrinksEveryFileAndRecordsTheBatch()
    {
        var session = NewSession();
        var paths = new[] { FakeJpeg("a.jpg"), FakeJpeg("b.jpg") };

        var ranJobs = await RunUntilIdle(session, () => session.Start(paths, Goal.Auto));

        Assert.True(ranJobs);
        Assert.Equal(2, session.Results.Count);
        Assert.All(session.Results, r => Assert.True(r.OutputBytes < r.OriginalBytes));
        Assert.Equal(1, session.SessionBatchCount);
        Assert.Equal(Goal.Auto, session.LastGoal);
        Assert.Equal(20_000, settings.Savings);
        Assert.False(session.IsProcessing);
    }

    [Fact]
    public async Task SecondBatchAddsToTheSameSessionAndSkipsKnownFiles()
    {
        var session = NewSession();
        var a = FakeJpeg("a.jpg");
        await RunUntilIdle(session, () => session.Start(new[] { a }, Goal.Auto));

        await RunUntilIdle(session, () => session.Start(new[] { a, FakeJpeg("c.jpg") }, Goal.Smallest));

        Assert.Equal(2, session.Items.Count);
        Assert.Equal(2, session.SessionBatchCount);
        Assert.Equal(Goal.Smallest, session.BatchGoal);
    }

    [Fact]
    public async Task UnsupportedFilesAreToldAndRunNoJobs()
    {
        var session = NewSession();
        var text = Path.Combine(folder, "notes.txt");
        File.WriteAllText(text, "hello");

        var ranJobs = await RunUntilIdle(session, () => session.Start(new[] { text }, Goal.Auto));

        Assert.False(ranJobs);
        Assert.Empty(session.Items);
        Assert.Equal(1, session.SkippedCount);
        var notice = Assert.Single(notices);
        Assert.Equal(SessionNoticeKind.Unsupported, notice.Kind);
        Assert.Equal(["notes.txt"], notice.FileNames);
    }

    [Fact]
    public async Task FullDiskStopsTheBatchBeforeAnyJob()
    {
        var session = NewSession(hasRoom: _ => false);

        var ranJobs = await RunUntilIdle(session, () => session.Start(new[] { FakeJpeg("a.jpg") }, Goal.Auto));

        Assert.False(ranJobs);
        Assert.Empty(session.Items);
        Assert.Equal(0, engine.Calls);
        Assert.Equal(SessionNoticeKind.NotEnoughDiskSpace, Assert.Single(notices).Kind);
    }

    [Fact]
    public async Task LockedFileAsksForAPasswordAndUnlockRunsItAgain()
    {
        var session = NewSession();
        var locked = FakeJpeg("locked.jpg");
        await RunUntilIdle(session, () => session.Start(new[] { locked }, Goal.Auto));
        var item = Assert.Single(session.Items);
        Assert.True(item.NeedsPassword);

        await RunUntilIdle(session, () => session.Unlock(item.Id, "secret"));

        var result = Assert.Single(session.Results);
        Assert.Equal(locked, result.SourcePath);
        Assert.Equal("secret", session.Password(locked));
        Assert.Equal("secret", engine.LastPassword);
    }

    [Fact]
    public async Task KeepOriginalFormatRunsAgainAndCanBeUndone()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start(new[] { FakeJpeg("a.jpg") }, Goal.Auto));
        var first = Assert.Single(session.Items);

        await RunUntilIdle(session, () => session.KeepOriginalFormat(first.Id));
        Assert.Equal(OutputPreference.KeepOriginal, engine.LastPreference);
        var second = Assert.Single(session.Items);
        Assert.NotEqual(first.Id, second.Id);

        session.UndoKeepOriginal(second.Id);
        Assert.Equal(first.Id, Assert.Single(session.Items).Id);
        Assert.Empty(session.FormatUndo);
    }

    [Fact]
    public async Task DamagedResultIsNotSavedNextToTheOriginal()
    {
        settings.SaveMode = SaveMode.NextToOriginal;
        var session = NewSession(realWriter: true);
        var original = FakeJpeg("a.jpg");
        var before = File.ReadAllBytes(original);

        await RunUntilIdle(session, () => session.Start(new[] { original }, Goal.Auto));
        await session.WhenSettled();

        Assert.Equal(SessionNoticeKind.SaveDamaged, Assert.Single(notices).Kind);
        Assert.Null(Assert.Single(session.Items).SavedPath);
        Assert.Equal(before, File.ReadAllBytes(original));
        Assert.Single(Directory.GetFiles(folder, "a*"));
    }

    [Fact]
    public async Task ResultIsSavedNextToTheOriginalWithTheSuffix()
    {
        settings.SaveMode = SaveMode.NextToOriginal;
        var session = NewSession(realEngines: true);
        var original = TestImages.WriteJpeg(Path.Combine(folder, "photo.jpg"), TestImages.Photo(600, 400));
        var before = File.ReadAllBytes(original);
        string? saved = null;
        session.Saved += path => saved = path;

        await RunUntilIdle(session, () => session.Start(new[] { original }, Goal.Auto));
        await session.WhenSettled();

        Assert.Equal(Path.Combine(folder, "photo-small.jpg"), saved);
        Assert.Equal(saved, Assert.Single(session.Items).SavedPath);
        Assert.True(File.Exists(saved));
        Assert.Equal(before, File.ReadAllBytes(original));
    }

    [Fact]
    public async Task SavingToAFolderAsksOnceAndRemembersTheFolder()
    {
        settings.SaveMode = SaveMode.ToFolder;
        var target = Directory.CreateDirectory(Path.Combine(folder, "out")).FullName;
        var asked = 0;
        var session = NewSession(chooseFolder: () => { asked++; return Task.FromResult<string?>(target); }, realEngines: true);
        var photo = TestImages.WriteJpeg(Path.Combine(folder, "photo.jpg"), TestImages.Photo(800, 600));
        string? saved = null;
        session.Saved += path => saved = path;

        await RunUntilIdle(session, () => session.Start(new[] { photo }, Goal.Auto));
        await session.WhenSettled();

        Assert.Equal(1, asked);
        Assert.Equal(target, settings.OutputFolder);
        Assert.Equal(target, Path.GetDirectoryName(saved));
    }

    [Fact]
    public async Task NoFolderChosenKeepsTheResultForDraggingOnly()
    {
        settings.SaveMode = SaveMode.ToFolder;
        var session = NewSession();

        await RunUntilIdle(session, () => session.Start(new[] { FakeJpeg("a.jpg") }, Goal.Auto));
        await session.WhenSettled();

        Assert.Equal(SessionNoticeKind.NoOutputFolder, Assert.Single(notices).Kind);
        Assert.NotNull(Assert.Single(session.Results));
    }

    [Fact]
    public async Task RemovingTheLastItemEmptiesTheSessionAndDeletesItsResult()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start(new[] { FakeJpeg("a.jpg") }, Goal.Auto));
        var item = Assert.Single(session.Items);
        var output = item.Result!.OutputPath;

        Assert.True(session.Remove(item.Id));
        Assert.False(session.Remove(item.Id));
        Assert.Empty(session.Items);
        await WaitFor(() => !File.Exists(output));
    }

    [Fact]
    public async Task EndingWithSlideOutKeepsItemsUntilTheyHaveLeft()
    {
        var session = NewSession();
        var locked = FakeJpeg("locked.jpg");
        await RunUntilIdle(session, () => session.Start(new[] { locked }, Goal.Auto));
        await RunUntilIdle(session, () => session.Unlock(session.Items[0].Id, "secret"));

        session.End(slideOut: true);

        Assert.Single(session.Items);
        Assert.Null(session.Password(locked));
        Assert.Equal(0, session.SessionBatchCount);
        session.DropLeaving();
        Assert.Empty(session.Items);
    }

    [Fact]
    public async Task NextBatchAfterEndingDropsTheLeavingItems()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start(new[] { FakeJpeg("a.jpg") }, Goal.Auto));
        session.End(slideOut: true);

        await RunUntilIdle(session, () => session.Start(new[] { FakeJpeg("b.jpg") }, Goal.Auto));

        Assert.Equal("b.jpg", Assert.Single(session.Items).Name);
        Assert.Equal(1, session.SessionBatchCount);
    }

    [Fact]
    public async Task MergeOrderCanBeRearranged()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start(new[] { FakeJpeg("a.jpg"), FakeJpeg("b.jpg"), FakeJpeg("c.jpg") }, Goal.Auto));

        Assert.True(session.PrepareMerge());
        var order = session.MergeOrder.ToList();
        session.MoveMergeItem(order[0], 1);
        session.MoveMergeItemTo(order[2], 0);

        Assert.Equal([order[2], order[1], order[0]], session.MergeOrder);
        Assert.Equal(3, session.MergeItems.Count);
    }

    [Fact]
    public void NothingToMergeWithFewerThanTwoResults()
    {
        var session = NewSession();
        Assert.False(session.PrepareMerge());
        Assert.False(session.CanMerge);
    }

    [Fact]
    public async Task WhenSettledWaitsForTheSaveAfterTheLastJob()
    {
        settings.SaveMode = SaveMode.NextToOriginal;
        var session = NewSession(realEngines: true);
        var photo = TestImages.WriteJpeg(Path.Combine(folder, "photo.jpg"), TestImages.Photo(600, 400));

        session.Start(new[] { photo }, Goal.Auto);
        await session.WhenSettled();

        Assert.NotNull(Assert.Single(session.Items).SavedPath);
    }

    [Fact]
    public async Task TinyWithVisibleLossGetsABetterQualityAlternativeThatCanBeSwapped()
    {
        engine.TinyLevel = QualityLevel.SlightlyVisible;
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start(new[] { FakeJpeg("a.jpg") }, Goal.Smallest));
        await WaitFor(() => session.Results.Single().Alternative != null);
        var item = Assert.Single(session.Items);
        var tiny = item.Result!;
        var better = tiny.Alternative!;

        Assert.Equal(QualityLevel.NoVisibleDifference, better.Level);
        Assert.True(better.OutputBytes > tiny.OutputBytes);
        Assert.Equal(better.OutputBytes, session.TotalAfterSwap(item));

        session.SwapQuality(item.Id);
        Assert.Equal(better.OutputBytes, item.Result!.OutputBytes);
        Assert.Contains(item.Id, session.SwappedItems);

        session.SwapQuality(item.Id);
        Assert.Equal(tiny.OutputBytes, item.Result!.OutputBytes);
        Assert.DoesNotContain(item.Id, session.SwappedItems);
    }

    [Fact]
    public async Task NoAlternativeWithoutVisibleLoss()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start(new[] { FakeJpeg("a.jpg") }, Goal.Smallest));
        await Task.Delay(200);

        Assert.Null(session.Results.Single().Alternative);
        Assert.Null(session.TotalAfterSwap(session.Items.Single()));
    }

    [Fact]
    public async Task TargetLimitFollowsTheBatchTargetOnlyForSizeGoals()
    {
        settings.TargetBytes = 300_000;
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start(new[] { FakeJpeg("a.jpg") }, Goal.CustomSize));
        Assert.Equal(300_000, session.TargetLimit(session.Items.Single()));

        session.Clear();
        await RunUntilIdle(session, () => session.Start(new[] { FakeJpeg("b.jpg") }, Goal.Auto));
        Assert.Null(session.TargetLimit(session.Items.Single()));
    }

    [Fact]
    public async Task MergingTwoResultsBuildsOnePdfToShrinkNext()
    {
        settings.TargetBytes = 2_000_000;
        var session = NewSession(realEngines: true);
        var paths = new[]
        {
            TestImages.WriteJpeg(Path.Combine(folder, "one.jpg"), TestImages.Photo(400, 300)),
            TestImages.WriteJpeg(Path.Combine(folder, "two.jpg"), TestImages.Photo(400, 300, seed: 7)),
        };
        await RunUntilIdle(session, () => session.Start(paths, Goal.Auto));
        Assert.True(session.PrepareMerge());
        session.MergeFitsSize = true;

        var merged = await session.MergeAsync("Combined.pdf");

        Assert.NotNull(merged);
        Assert.Equal(Goal.CustomSize, merged.Value.Goal);
        Assert.True(File.Exists(merged.Value.Path));
        var info = session.MergeInfos[merged.Value.Path];
        Assert.Equal(2, info.PageCount);
        Assert.Equal(2_000_000, info.Target);
        Assert.False(session.IsMerging);
    }

    [Fact]
    public async Task FailedMergeIsToldAndBuildsNothing()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start(new[] { FakeJpeg("a.jpg"), FakeJpeg("b.jpg") }, Goal.Auto));
        session.PrepareMerge();

        var merged = await session.MergeAsync("Combined.pdf");

        Assert.Null(merged);
        Assert.Equal(SessionNoticeKind.MergeFailed, Assert.Single(notices).Kind);
        Assert.False(session.IsMerging);
        Assert.Empty(session.MergeInfos);
    }

    [Fact]
    public async Task CancellingAMergeBuildsNothingAndLeavesNoFolder()
    {
        using var started = new ManualResetEventSlim();
        var session = NewSession(merge: (_, output, token) =>
        {
            File.WriteAllBytes(output, [1]);
            started.Set();
            token.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
            token.ThrowIfCancellationRequested();
            return new MergeResult(output, 2, new HashSet<MergeNote>());
        });
        var (flow, _) = NewFlow(session);
        await RunUntilIdle(session, () => flow.Drop([FakeJpeg("a.jpg"), FakeJpeg("b.jpg")], Goal.Auto));
        flow.RequestMerge();

        var merging = flow.Merge("Combined.pdf");
        started.Wait(TimeSpan.FromSeconds(10));
        flow.CancelMerge();
        await merging;

        Assert.Equal(PanelPhase.Results, flow.Phase);
        Assert.Equal(2, session.Items.Count);
        Assert.False(session.IsMerging);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(folder, "inbox")));
    }

    [Fact]
    public async Task ClearEmptiesTheListButKeepsTheSessionData()
    {
        var session = NewSession();
        var locked = FakeJpeg("locked.jpg");
        await RunUntilIdle(session, () => session.Start(new[] { locked }, Goal.Auto));
        await RunUntilIdle(session, () => session.Unlock(session.Items[0].Id, "secret"));

        session.Clear();

        Assert.Empty(session.Items);
        Assert.Equal(0, session.SkippedCount);
        Assert.Equal("secret", session.Password(locked));
    }

    [Fact]
    public async Task EndingWithoutSlideOutEmptiesEverythingAtOnce()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start(new[] { FakeJpeg("a.jpg"), FakeJpeg("b.jpg") }, Goal.Auto));
        session.PrepareMerge();

        session.End(slideOut: false);

        Assert.Empty(session.Items);
        Assert.Empty(session.MergeOrder);
        Assert.Equal(0, session.SessionBatchCount);
    }

    [Fact]
    public async Task FinishedBatchesAreRememberedInTheHistoryUntilCleared()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start(new[] { FakeJpeg("a.jpg") }, Goal.Auto));
        await WaitFor(() => session.History.Count == 1);

        session.ClearHistory();

        Assert.Empty(session.History);
        session.ReloadHistory();
        await Task.Delay(200);
        Assert.Empty(session.History);
    }

    async Task WaitFor(Func<bool> condition)
    {
        var started = DateTime.UtcNow;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(90), "condition not reached; notices: " + string.Join(", ", notices.Select(n => n.Kind)));
            await Task.Delay(20);
        }
    }
}
