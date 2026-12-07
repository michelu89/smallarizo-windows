namespace Smallarizo.Imaging;

public sealed record EncodeMetadata(byte[]? Exif, byte[]? Iptc, byte[]? Icc, double? Dpi)
{
    public static readonly EncodeMetadata None = new(null, null, null, null);
}
