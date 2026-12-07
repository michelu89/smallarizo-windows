namespace Smallarizo.Sessions.Tests;

public sealed partial class SessionTests
{
    readonly FakeMail mailer = new();

    MailHandoff NewMail(Session session, List<MailStep> steps, long limit = 1_000_000)
    {
        var mail = new MailHandoff(session, mailer, () => "a@b.c") { FollowUpDelay = TimeSpan.Zero, Limit = limit };
        mail.Step += steps.Add;
        return mail;
    }

    [Fact]
    public async Task MailComposesSmallResultsWithTheRecipient()
    {
        var session = NewSession();
        var steps = new List<MailStep>();
        var mail = NewMail(session, steps);
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Auto));

        await mail.Request();

        Assert.Equal([MailStep.Composed], steps);
        var call = Assert.Single(mailer.Calls);
        Assert.Equal("a@b.c", call.Recipient);
        Assert.Equal(session.ResultPaths, call.Files);
    }

    [Fact]
    public async Task MailOffersShrinkingWhenResultsAreTooLarge()
    {
        var session = NewSession();
        var steps = new List<MailStep>();
        var mail = NewMail(session, steps, limit: 5_000);
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Auto));

        await mail.Request();

        Assert.Equal([MailStep.OfferShrinking], steps);
        Assert.Empty(mailer.Calls);
    }

    [Theory]
    [InlineData(MailOutcome.Unavailable, MailStep.ShareInstead)]
    [InlineData(MailOutcome.Failed, MailStep.FailedShareInstead)]
    [InlineData(MailOutcome.Cancelled, MailStep.Cancelled)]
    public async Task MailFallsBackToSharing(MailOutcome outcome, MailStep expected)
    {
        var session = NewSession();
        var steps = new List<MailStep>();
        var mail = NewMail(session, steps);
        mailer.Outcome = outcome;
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Auto));

        await mail.Compose();

        Assert.Equal([expected], steps);
    }

    [Fact]
    public async Task ShrinkingForMailComposesOnceTheNewBatchIsDone()
    {
        var session = NewSession();
        var steps = new List<MailStep>();
        var mail = NewMail(session, steps);
        var source = FakeJpeg("a.jpg");
        await RunUntilIdle(session, () => session.Start([source], Goal.Auto));
        await mail.BatchesFinished(true);
        Assert.Empty(mailer.Calls);

        var ran = await RunUntilIdle(session, () => Assert.True(mail.Shrink()));
        Assert.Equal(Goal.Email5MB, session.Items.Single().Goal);
        Assert.Equal(source, session.Items.Single().SourcePath);
        await mail.BatchesFinished(ran);
        await mail.BatchesFinished(true);

        Assert.Equal([MailStep.Composed], steps);
        Assert.Single(mailer.Calls);
    }

    [Fact]
    public async Task ShrinkingWithoutResultsDoesNotWaitForMail()
    {
        var session = NewSession();
        var mail = NewMail(session, []);

        Assert.False(mail.Shrink());
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Auto));
        await mail.BatchesFinished(true);

        Assert.Empty(mailer.Calls);
    }

    [Fact]
    public async Task CancellingTheShrinkForgetsTheMail()
    {
        var session = NewSession();
        var mail = NewMail(session, []);
        await RunUntilIdle(session, () => session.Start([FakeJpeg("a.jpg")], Goal.Auto));

        await RunUntilIdle(session, () => Assert.True(mail.Shrink()));
        mail.Forget();
        session.Clear();
        await RunUntilIdle(session, () => session.Start([FakeJpeg("b.jpg")], Goal.Auto));
        await mail.BatchesFinished(true);

        Assert.Empty(mailer.Calls);
    }
}
