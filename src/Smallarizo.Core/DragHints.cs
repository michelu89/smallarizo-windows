namespace Smallarizo.Core;

public static class DragHints
{
    public static (ConversionHint Hint, ImageKind? Kind) For(IEnumerable<ImageKind> kinds, OutputPreference preference)
    {
        var list = kinds.ToList();
        switch (preference)
        {
            case OutputPreference.KeepOriginal:
                return (ConversionHint.None, null);
            case OutputPreference.Webp:
                return list.Any(k => k.IsRaster() && k != ImageKind.Webp) ? (ConversionHint.WillBeWebp, null) : (ConversionHint.None, null);
            default:
                foreach (var kind in list)
                {
                    if (kind is ImageKind.Tiff or ImageKind.Bmp or ImageKind.Gif or ImageKind.Avif or ImageKind.Jxl)
                    {
                        return kind == ImageKind.Gif ? (ConversionHint.GifAsPng, kind) : (ConversionHint.PngOrJpeg, kind);
                    }
                }
                return (ConversionHint.None, null);
        }
    }
}
