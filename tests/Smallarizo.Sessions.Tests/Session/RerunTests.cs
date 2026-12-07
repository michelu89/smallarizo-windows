namespace Smallarizo.Sessions.Tests;

public sealed partial class SessionTests
{
    [Fact]
    public async Task KeepOriginalFormatKeepsTheBudgetShareAndTarget()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg"), FakeJpeg("b.jpg")], Goal.CustomSize, 300_000));
        var first = session.Items.First();
        var share = first.Job!.ByteBudget;

        await RunUntilIdle(session, () => session.KeepOriginalFormat(first.Id));

        Assert.Equal(150_000, share);
        Assert.Equal(share, engine.LastBudget);
        var rerun = session.Items.First();
        Assert.Equal(300_000, session.TargetLimit(rerun));
        Assert.Equal(share, rerun.Job!.ByteBudget);
    }

    [Fact]
    public async Task UnlockKeepsTheCustomTarget()
    {
        var session = NewSession();
        var locked = FakeJpeg("locked.jpg");
        await RunUntilIdle(session, () => session.Start([locked], Goal.CustomSize, 250_000));

        await RunUntilIdle(session, () => session.Unlock(session.Items.Single().Id, "secret"));

        Assert.Equal(250_000, engine.LastBudget);
        Assert.Equal(250_000, session.TargetLimit(session.Items.Single()));
    }

    [Fact]
    public async Task TargetLimitBelongsToTheItemNotTheLastBatch()
    {
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.CustomSize, 300_000));
        await RunUntilIdle(session, () => session.Start([FakeJpeg("bb.jpg")], Goal.CustomSize, 800_000));

        var older = session.Items.Single(i => i.Name == "a.jpg");
        Assert.Equal(300_000, session.TargetLimit(older));
    }

    [Fact]
    public async Task ClearingForgetsTheWayBackToTheOldFormat()
    {
        var session = NewSession();
        var source = FakeJpeg("a.jpg");
        await RunUntilIdle(session, () => session.Start([source], Goal.Auto));
        await RunUntilIdle(session, () => session.KeepOriginalFormat(session.Items.Single().Id));
        Assert.Single(session.FormatUndo);

        session.Clear();
        await RunUntilIdle(session, () => session.Start([source], Goal.Email5MB));

        Assert.Empty(session.FormatUndo);
        session.UndoKeepOriginal(session.Items.Single().Id);
        Assert.Equal(Goal.Email5MB, session.Items.Single().Goal);
    }

    [Fact]
    public async Task BetterQualityRunsWithThePassword()
    {
        engine.TinyLevel = QualityLevel.SlightlyVisible;
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("locked.jpg")], Goal.Smallest));

        await RunUntilIdle(session, () => session.Unlock(session.Items.Single().Id, "secret"));
        await WaitFor(() => session.Results.Single().Alternative != null);

        Assert.Equal("secret", engine.Passwords.Last());
    }

    [Fact]
    public async Task RemovingAnItemDeletesItsAlternativeToo()
    {
        engine.TinyLevel = QualityLevel.SlightlyVisible;
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Smallest));
        await WaitFor(() => session.Results.Single().Alternative != null);
        var result = session.Results.Single();

        session.Remove(session.Items.Single().Id);

        await WaitFor(() => !File.Exists(result.OutputPath) && !File.Exists(result.Alternative!.OutputPath));
    }

    [Fact]
    public async Task CancelStopsTheBetterQualityWork()
    {
        engine.TinyLevel = QualityLevel.SlightlyVisible;
        var session = NewSession();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Smallest));
        session.Cancel();

        var waiting = session.WhenSettled();
        var settled = await Task.WhenAny(waiting, Task.Delay(TimeSpan.FromSeconds(30)));

        Assert.Same(waiting, settled);
    }
}
