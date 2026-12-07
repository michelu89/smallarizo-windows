namespace Smallarizo.Core;

public static class MailSizePolicy
{
    public static readonly long Limit = GoalSpec.For(Goal.Email5MB).TargetBytes!.Value;

    public static bool ShouldOfferShrinking(long totalBytes, long? limit = null) => totalBytes > (limit ?? Limit);
}
