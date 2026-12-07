namespace Smallarizo.Sessions.Tests;

public sealed partial class SessionTests
{
    [Fact]
    public async Task SwappingQualityReplacesTheSavedCopy()
    {
        settings.SaveMode = SaveMode.NextToOriginal;
        engine.TinyLevel = QualityLevel.SlightlyVisible;
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Smallest));
        await WaitFor(() => session.Results.Single().Alternative != null);
        await session.WhenSettled();
        var item = session.Items.Single();
        var better = item.Result!.Alternative!;

        session.SwapQuality(item.Id);
        await session.WhenSettled();

        Assert.NotNull(item.SavedPath);
        Assert.Equal(better.OutputBytes, new FileInfo(item.SavedPath).Length);
        Assert.Single(Directory.GetFiles(folder, "a-small*"));
    }

    [Fact]
    public async Task KeepOriginalFormatDoesNotCountTwice()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Auto));
        await RunUntilIdle(session, () => session.KeepOriginalFormat(session.Items.Single().Id));
        await session.WhenSettled();

        Assert.Equal(10_000, settings.Savings);
        await WaitFor(() => session.History.Count == 1);
    }

    [Fact]
    public async Task UndoingKeepOriginalSavesThePreviousResultAgain()
    {
        settings.SaveMode = SaveMode.NextToOriginal;
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Auto));
        await RunUntilIdle(session, () => session.KeepOriginalFormat(session.Items.Single().Id));
        await session.WhenSettled();

        session.UndoKeepOriginal(session.Items.Single().Id);
        await session.WhenSettled();

        var restored = session.Items.Single();
        Assert.NotNull(restored.SavedPath);
        Assert.True(File.Exists(restored.SavedPath));
        Assert.Single(Directory.GetFiles(folder, "a-small*"));
    }

    [Fact]
    public async Task DecliningTheOutputFolderAsksOncePerBatch()
    {
        settings.SaveMode = SaveMode.ToFolder;
        var asked = 0;
        var session = NewSession(chooseFolder: () =>
        {
            Interlocked.Increment(ref asked);
            return Task.FromResult<string?>(null);
        });

        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg"), FakeJpeg("bb.jpg"), FakeJpeg("ccc.jpg")], Goal.Auto));
        await session.WhenSettled();

        Assert.Equal(1, asked);
    }

    [Fact]
    public async Task CancellingKeepOriginalBringsTheOldResultBack()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Auto));
        var first = session.Items.Single();
        engine.Delay = TimeSpan.FromSeconds(5);

        await RunUntilIdle(session, () =>
        {
            session.KeepOriginalFormat(first.Id);
            session.Cancel();
        });

        var item = session.Items.Single();
        Assert.Equal(first.Id, item.Id);
        Assert.NotNull(item.Result);
        Assert.Empty(session.FormatUndo);
    }

    bool failSaves;

    [Fact]
    public async Task AFailedSaveOnSwapKeepsTheOldCopy()
    {
        settings.SaveMode = SaveMode.NextToOriginal;
        engine.TinyLevel = QualityLevel.SlightlyVisible;
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Smallest));
        await WaitFor(() => session.Results.Single().Alternative != null);
        await session.WhenSettled();
        var item = session.Items.Single();
        var first = item.SavedPath!;
        failSaves = true;

        session.SwapQuality(item.Id);
        await session.WhenSettled();

        Assert.True(File.Exists(first));
    }

    [Fact]
    public async Task SwappingKeepsTheSavedName()
    {
        settings.SaveMode = SaveMode.NextToOriginal;
        engine.TinyLevel = QualityLevel.SlightlyVisible;
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Smallest));
        await WaitFor(() => session.Results.Single().Alternative != null);
        await session.WhenSettled();
        var item = session.Items.Single();
        var first = item.SavedPath;

        session.SwapQuality(item.Id);
        await session.WhenSettled();

        Assert.Equal(first, item.SavedPath);
        Assert.Equal(SavePlace.NextToOriginal, item.Saved!.Place);
    }

    [Fact]
    public async Task ShrinkingForMailReplacesInsteadOfAdding()
    {
        settings.SaveMode = SaveMode.NextToOriginal;
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg"), FakeJpeg("bb.jpg")], Goal.Auto));
        await session.WhenSettled();
        await WaitFor(() => session.History.Count == 2);
        var savings = settings.Savings;

        await RunUntilIdle(session, () => session.RerunAll(Goal.Email5MB));
        await session.WhenSettled();

        Assert.Equal(savings, settings.Savings);
        Assert.Equal(2, session.Items.Count);
        Assert.All(session.Items, i => Assert.Equal(Goal.Email5MB, i.Goal));
        await WaitFor(() => session.History.Count == 2);
        Assert.Single(Directory.GetFiles(folder, "a-small*"));
        Assert.Single(Directory.GetFiles(folder, "bb-small*"));
    }

    [Fact]
    public async Task TwoQuickSwapsLeaveOneCopy()
    {
        settings.SaveMode = SaveMode.NextToOriginal;
        engine.TinyLevel = QualityLevel.SlightlyVisible;
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Smallest));
        await WaitFor(() => session.Results.Single().Alternative != null);
        await session.WhenSettled();
        var item = session.Items.Single();

        session.SwapQuality(item.Id);
        session.SwapQuality(item.Id);
        await session.WhenSettled();

        var copy = Assert.Single(Directory.GetFiles(folder, "a-small*"));
        Assert.Equal(item.Result!.OutputBytes, new FileInfo(copy).Length);
        Assert.Equal(copy, item.SavedPath);
    }

    [Fact]
    public async Task CancellingTheMailShrinkBringsTheResultsBack()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg"), FakeJpeg("bb.jpg")], Goal.Auto));
        var before = session.Items.Select(i => i.Result!.OutputPath).Order().ToList();
        engine.Delay = TimeSpan.FromSeconds(5);

        await RunUntilIdle(session, () =>
        {
            session.RerunAll(Goal.Email5MB);
            session.Cancel();
        });

        Assert.All(session.Items, i => Assert.Equal(JobStatus.Finished, i.State.Status));
        Assert.Equal(before, session.Items.Select(i => i.Result!.OutputPath).Order().ToList());
        Assert.All(before, path => Assert.True(File.Exists(path)));
    }

    [Fact]
    public async Task ClearingDuringTheMailShrinkReleasesTheOldResults()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg"), FakeJpeg("bb.jpg")], Goal.Auto));
        var before = session.Items.Select(i => i.Result!.OutputPath).ToList();
        engine.Delay = TimeSpan.FromSeconds(5);

        session.RerunAll(Goal.Email5MB);
        await WaitFor(() => session.Items.Count == 2);
        session.Clear();
        await session.WhenSettled();

        await WaitFor(() => before.All(path => !File.Exists(path)));
        Assert.Empty(session.Items);
    }

    [Fact]
    public async Task EndingTheSessionDuringARerunLeavesNoOldCard()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg"), FakeJpeg("bb.jpg")], Goal.Auto));
        engine.Delay = TimeSpan.FromSeconds(5);

        session.RerunAll(Goal.Email5MB);
        await WaitFor(() => session.Items.Count == 2);
        session.End(slideOut: true);
        await session.WhenSettled();
        session.DropLeaving();

        Assert.Empty(session.Items);
    }

    [Fact]
    public async Task RemovingAKeptFormatItemForgetsItsUndo()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Auto));
        await RunUntilIdle(session, () => session.KeepOriginalFormat(session.Items.Single().Id));
        var item = session.Items.Single();
        Assert.True(session.FormatUndo.ContainsKey(item.Id));

        session.Remove(item.Id);

        Assert.Empty(session.FormatUndo);
    }
}
