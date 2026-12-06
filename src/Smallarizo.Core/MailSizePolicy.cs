namespace Smallarizo.Core;

public static class MailSizePolicy
{
    public const long Limit = 5_000_000;

    public static bool ShouldOfferShrinking(long totalBytes, long limit = Limit) => totalBytes > limit;
}
