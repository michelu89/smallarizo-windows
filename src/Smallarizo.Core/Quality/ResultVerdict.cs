namespace Smallarizo.Core;

public static class ResultVerdict
{
    public static bool WorthAlternative(long original, long main, long alternative) => alternative < original && alternative > main;

    public static bool Missed(Job job, long bytes) => job.ByteBudget is long budget && bytes > budget;

    public static async Task<CompressionOutput> Judge(Job job, CompressionOutput output, IPassThrough passThrough)
    {
        if (!output.IsPassThrough && output.Data.LongLength < job.OriginalBytes)
        {
            var alternative = output.Alternative is { } better && WorthAlternative(job.OriginalBytes, output.Data.LongLength, better.Data.LongLength)
                ? better
                : null;
            return output.With(output.MissedTarget || Missed(job, output.Data.LongLength), alternative);
        }
        var kept = output.IsPassThrough ? output : await passThrough.Keep(job, PassThroughReason.AlreadyOptimal, output.Notes).ConfigureAwait(false);
        return kept.With(Missed(job, kept.Data.LongLength), null);
    }
}
