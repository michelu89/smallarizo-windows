using Smallarizo.Core;

namespace Smallarizo.Imaging;

public sealed class OriginalPassThrough : IPassThrough
{
    public static readonly OriginalPassThrough Instance = new();

    public async Task<CompressionOutput> Keep(Job job, PassThroughReason reason, IReadOnlySet<ResultNote>? notes = null)
    {
        var original = await RawPassThrough.ReadOriginal(job.SourcePath).ConfigureAwait(false);
        var stripped = job.Kind.IsRaster() ? MetadataSanitizer.LosslessStrip(original, job.Kind) : null;
        var data = stripped != null && stripped.Length <= original.Length ? stripped : original;
        return new CompressionOutput(data, job.Kind, reason, notes: notes);
    }
}
