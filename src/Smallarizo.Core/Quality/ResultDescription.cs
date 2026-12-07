namespace Smallarizo.Core;

public readonly record struct ResultDescription(ResultDescriptionKind Kind, long Bytes = 0, ImageKind? Format = null, int? LongEdge = null)
{
    public static ResultDescription? Describe(IReadOnlyList<JobResult> results, long? target)
    {
        if (results.Count == 0) return null;
        if (results.All(r => r.PassThrough != null))
        {
            if (results.All(r => r.PassThrough == PassThroughReason.SignedPdf)) return new(ResultDescriptionKind.SignedPdfUnchanged);
            if (results.All(r => r.PassThrough == PassThroughReason.Animated)) return new(ResultDescriptionKind.AnimatedUnchanged);
            if (results.All(r => r.PassThrough == PassThroughReason.MultiPage)) return new(ResultDescriptionKind.MultiPageUnchanged);
            if (target is long t && results.Sum(r => r.OriginalBytes) <= t) return new(ResultDescriptionKind.AlreadyUnderTarget, t);
            if (target is long missed && results.Any(r => r.MissedTarget)) return new(ResultDescriptionKind.TargetMissed, missed);
            return new(ResultDescriptionKind.AlreadyOptimal);
        }
        if (target is long limit)
        {
            if (results.Any(r => r.MissedTarget)) return new(ResultDescriptionKind.TargetMissed, limit);
            var original = results.Sum(r => r.OriginalBytes);
            return original <= limit
                ? new(ResultDescriptionKind.AlreadyUnderTarget, limit)
                : new(ResultDescriptionKind.FitsTarget, limit);
        }
        var changed = results.Where(r => r.PassThrough == null).ToList();
        if (changed.Count > 0 && changed.All(r => r.OutputKind == ImageKind.Svg)) return new(ResultDescriptionKind.VectorCleaned);
        var outputKinds = changed.Select(r => r.OutputKind).Distinct().ToList();
        var converted = changed.Any(r => r.OutputKind != r.SourceKind);
        ImageKind? format = converted && outputKinds.Count == 1 ? outputKinds[0] : null;
        var resized = changed.Where(r => r.SourceLongEdge is int before && r.OutputLongEdge is int after && after < before).ToList();
        int? longEdge = resized.Count == 0 ? null : resized.Max(r => r.OutputLongEdge);
        return new(ResultDescriptionKind.Changed, 0, format, longEdge);
    }
}
