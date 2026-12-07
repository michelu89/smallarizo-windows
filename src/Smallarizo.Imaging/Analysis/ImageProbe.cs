using Smallarizo.Core;

namespace Smallarizo.Imaging;

public sealed class ImageProbe(Func<string, bool>? pdfReadable = null) : IMediaProbe
{
    public ProbeResult ProbeImage(string path, ImageKind kind)
    {
        try
        {
            var source = ImageCodec.Open(path, kind);
            return new ProbeResult(true, source.Width, source.Height);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return new ProbeResult(false, 0, 0);
        }
    }

    public bool IsReadablePdf(string path) => pdfReadable?.Invoke(path) ?? false;
}
