using Smallarizo.Core;
using Smallarizo.Imaging.Metadata;

namespace Smallarizo.Imaging;

public static class MetadataSanitizer
{
    public static byte[]? LosslessStrip(byte[] original, ImageKind kind)
    {
        var stripped = kind switch
        {
            ImageKind.Jpeg => JpegFile.StripPrivate(original),
            ImageKind.Png => PngFile.StripPrivate(original),
            _ => null,
        };
        if (stripped == null) return null;
        return ImageCodec.DecodeBytes(stripped, 64) != null ? stripped : null;
    }
}
