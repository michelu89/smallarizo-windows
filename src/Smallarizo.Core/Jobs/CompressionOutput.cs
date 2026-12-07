namespace Smallarizo.Core;

public sealed class CompressionOutput
{
    public CompressionOutput(
        byte[] data, ImageKind kind, PassThroughReason? passThrough = null, double? quality = null, double? ssim = null,
        bool missedTarget = false, IReadOnlySet<ResultNote>? notes = null, QualityLevel? level = null,
        QualityAlternative? alternative = null)
    {
        Data = data;
        Kind = kind;
        PassThrough = passThrough;
        Quality = quality;
        Ssim = ssim;
        MissedTarget = missedTarget;
        Notes = notes ?? new HashSet<ResultNote>();
        Level = passThrough != null ? QualityLevel.Lossless : level;
        Alternative = alternative;
    }

    public byte[] Data { get; }
    public ImageKind Kind { get; }
    public PassThroughReason? PassThrough { get; }
    public bool IsPassThrough => PassThrough != null;
    public double? Quality { get; }
    public double? Ssim { get; }
    public bool MissedTarget { get; }
    public IReadOnlySet<ResultNote> Notes { get; }
    public QualityLevel? Level { get; }
    public QualityAlternative? Alternative { get; }

    public CompressionOutput With(bool missedTarget, QualityAlternative? alternative) =>
        new(Data, Kind, PassThrough, Quality, Ssim, missedTarget, Notes, Level, alternative);
}
