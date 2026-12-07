namespace Smallarizo.Core;

public sealed record JobResult
{
    public required Guid JobId { get; init; }
    public required string SourcePath { get; init; }
    public required string OutputPath { get; init; }
    public required ImageKind OutputKind { get; init; }
    public required long OriginalBytes { get; init; }
    public required long OutputBytes { get; init; }
    public PassThroughReason? PassThrough { get; init; }
    public bool MissedTarget { get; init; }
    public long? Budget { get; init; }
    public IReadOnlySet<ResultNote> Notes { get; init; } = new HashSet<ResultNote>();
    public required ImageKind SourceKind { get; init; }
    public int? SourceLongEdge { get; init; }
    public int? OutputLongEdge { get; init; }
    public QualityLevel? Level { get; init; }
    public ResultAlternative? Alternative { get; init; }

    public bool WasAlreadyOptimal => PassThrough == PassThroughReason.AlreadyOptimal;

    public double SavedFraction => OriginalBytes > 0 ? Math.Max(0, 1 - (double)OutputBytes / OriginalBytes) : 0;

    public bool OffersBetterQuality =>
        Alternative is not null && Level is QualityLevel level && level.SacrificesQuality() && !Alternative.Level.SacrificesQuality();

    public JobResult? Swapped(IImageGeometry? geometry = null)
    {
        if (Alternative is null || Level is not QualityLevel level) return null;
        return this with
        {
            OutputPath = Alternative.OutputPath,
            OutputKind = Alternative.OutputKind,
            OutputBytes = Alternative.OutputBytes,
            PassThrough = null,
            MissedTarget = Budget is long budget && Alternative.OutputBytes > budget,
            OutputLongEdge = Alternative.OutputKind.IsImage() ? geometry?.LongEdge(Alternative.OutputPath) ?? OutputLongEdge : null,
            Level = Alternative.Level,
            Alternative = new ResultAlternative(OutputPath, OutputKind, OutputBytes, level),
        };
    }
}
