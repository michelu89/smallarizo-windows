using Smallarizo.Core;

namespace Smallarizo.Sessions;

public sealed class MailHandoff(Session session, IMailComposer composer, Func<string?> recipient)
{
    bool followUp;

    public TimeSpan FollowUpDelay { get; init; } = TimeSpan.FromMilliseconds(350);

    public long Limit { get; init; } = MailSizePolicy.Limit;

    public event Action<MailStep>? Step;

    public Task Request()
    {
        if (session.ResultPaths.Count == 0) return Task.CompletedTask;
        if (MailSizePolicy.ShouldOfferShrinking(session.TotalOutputBytes, Limit))
        {
            Step?.Invoke(MailStep.OfferShrinking);
            return Task.CompletedTask;
        }
        return Compose();
    }

    public bool Shrink()
    {
        followUp = session.RerunAll(Goal.Email5MB);
        return followUp;
    }

    public void Forget() => followUp = false;

    public async Task Compose()
    {
        var paths = session.ResultPaths;
        if (paths.Count == 0) return;
        var outcome = await composer.Compose(paths, recipient());
        Log.Write("mail: " + outcome);
        Step?.Invoke(outcome switch
        {
            MailOutcome.Composed => MailStep.Composed,
            MailOutcome.Cancelled => MailStep.Cancelled,
            MailOutcome.Unavailable => MailStep.ShareInstead,
            _ => MailStep.FailedShareInstead,
        });
    }

    public async Task BatchesFinished(bool ranJobs)
    {
        if (!ranJobs || !followUp || session.Results.Count == 0 || session.IsProcessing) return;
        followUp = false;
        if (FollowUpDelay > TimeSpan.Zero) await Task.Delay(FollowUpDelay);
        await Compose();
    }
}
