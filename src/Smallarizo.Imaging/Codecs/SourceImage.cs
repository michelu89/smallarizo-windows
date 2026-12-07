using Smallarizo.Core;
using Smallarizo.Imaging.Metadata;

namespace Smallarizo.Imaging;

public sealed class SourceImage
{
    public required string Path { get; init; }
    public required ImageKind Kind { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required int Frames { get; init; }
    public int Orientation { get; init; } = 1;
    public double? Dpi { get; init; }
    public byte[]? Icc { get; init; }
    public ExifData? Exif { get; init; }
    public byte[]? Iptc { get; init; }
    internal byte[]? Bytes { get; init; }
    internal bool Native { get; init; }
    public int LongEdge => Math.Max(Width, Height);
    public long PixelCount => (long)Width * Height;
    public string UserComment => Exif?.UserComment ?? "";
}
