using Smallarizo.Core;

namespace Smallarizo.Imaging;

public sealed class ImageGeometry : IImageGeometry
{
    public int? LongEdge(string path)
    {
        var kind = ImageKindExtensions.FromPath(path);
        if (kind is null || !kind.Value.IsRaster()) return null;
        try
        {
            return ImageCodec.Open(path, kind.Value).LongEdge;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return null;
        }
    }

    public int? LongEdge(byte[] data)
    {
        var kind = ImageKindExtensions.Sniff(data);
        if (kind is null || !kind.Value.IsRaster()) return null;
        if (kind != ImageKind.Webp && Wic.InspectBytes(data) is { } info) return Math.Max(info.Width, info.Height);
        return ImageCodec.DecodeBytes(data)?.LongEdge;
    }
}
