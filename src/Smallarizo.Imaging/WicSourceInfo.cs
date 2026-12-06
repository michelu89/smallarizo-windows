namespace Smallarizo.Imaging;

public sealed class WicSourceInfo
{
    public required Guid Container { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required int Frames { get; init; }
    public int Orientation { get; init; } = 1;
    public double? Dpi { get; init; }
    public byte[]? Icc { get; init; }
    public int LongEdge => Math.Max(Width, Height);
    public long PixelCount => (long)Width * Height;
}
