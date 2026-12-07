namespace Smallarizo.Imaging;

public readonly record struct ImageAnalysis(bool HasAlpha, bool IsPhotoLike, double FlatRatio)
{
    public static ImageAnalysis Analyze(RgbaImage image, int sampleSide = 512)
    {
        var scale = Math.Min(1, (double)sampleSide / Math.Max(image.LongEdge, 1));
        var w = Math.Max(1, (int)(image.Width * scale));
        var h = Math.Max(1, (int)(image.Height * scale));
        var p = ScreenshotClassifier.Sample(image, w, h);
        var hasAlpha = false;
        int identical = 0, pairs = 0;
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var v = p[y * w + x];
                if (!hasAlpha && v >> 24 != 0xFF) hasAlpha = true;
                if (x > 0)
                {
                    pairs++;
                    if (v == p[y * w + x - 1]) identical++;
                }
            }
        }
        if (!hasAlpha && scale < 1) hasAlpha = image.HasTransparency;
        var flat = pairs > 0 ? (double)identical / pairs : 1;
        return new ImageAnalysis(hasAlpha, flat < 0.35, flat);
    }
}
