using System.Runtime.InteropServices;
using Smallarizo.Core;

namespace Smallarizo.Imaging;

public static class ScreenshotClassifier
{
    public readonly record struct Metrics(int UniqueColors, double HistogramPeak, double FlatRatio, double HardEdgeShare);

    public const int SampleSide = 256;

    static readonly HashSet<int> DisplayLongEdges =
    [
        1280, 1366, 1440, 1470, 1512, 1536, 1600, 1680, 1710, 1728, 1792, 1800, 1920, 2048, 2160, 2224, 2256, 2266, 2360, 2388,
        2400, 2420, 2436, 2496, 2532, 2556, 2560, 2622, 2688, 2732, 2736, 2778, 2796, 2868, 2880, 2940, 3000, 3024, 3200, 3240,
        3360, 3420, 3440, 3456, 3840, 4096, 4480, 5120, 6016,
    ];

    static readonly double[] DisplayRatios =
        [16.0 / 10, 16.0 / 9, 3.0 / 2, 4.0 / 3, 1.538, 1.54, 1.556, 2.165, 2.17, 2.333, 2.37, 1.433, 21.0 / 9];

    static readonly HashSet<int> HighDensityLongEdges = [2560, 2736, 2880, 3000, 3024, 3200, 3240, 3456, 3840, 4096, 5120, 6016];

    public static (bool IsScreenshot, bool IsRetina) ScreenshotTraits(
        double? dpi, string userComment, int width, int height, ImageKind kind, bool inScreenshotFolder)
    {
        var value = dpi ?? 0;
        var highDpi = Math.Abs(value - 144) < 0.5 || Math.Abs(value - 192) < 0.5;
        var saysScreenshot = userComment.Contains("screenshot", StringComparison.OrdinalIgnoreCase)
            || userComment.Contains("bildschirmfoto", StringComparison.OrdinalIgnoreCase);
        var longEdge = Math.Max(width, height);
        var shortEdge = Math.Max(Math.Min(width, height), 1);
        var ratio = (double)longEdge / shortEdge;
        var ratioMatches = DisplayRatios.Any(r => Math.Abs(r - ratio) / r < 0.006);
        var sizeMatches = ratioMatches && DisplayLongEdges.Contains(longEdge);
        var isScreenshot = saysScreenshot || (kind == ImageKind.Png && (highDpi || sizeMatches || inScreenshotFolder));
        var retina = isScreenshot && (highDpi || (sizeMatches && HighDensityLongEdges.Contains(longEdge)));
        return (isScreenshot, retina);
    }

    public static bool IsInScreenshotFolder(string path)
    {
        var folder = Path.GetDirectoryName(path) ?? "";
        var name = Path.GetFileName(folder);
        return name.Equals("Screenshots", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Bildschirmfotos", StringComparison.OrdinalIgnoreCase);
    }

    public static (ContentClass Content, Metrics Metrics) Classify(RgbaImage image)
    {
        var scale = Math.Min(1, (double)SampleSide / Math.Max(image.LongEdge, 1));
        var w = Math.Max(1, (int)(image.Width * scale));
        var h = Math.Max(1, (int)(image.Height * scale));
        var sample = Sample(image, w, h);
        var metrics = Measure(sample, w, h);
        return (Decide(metrics), metrics);
    }

    internal static uint[] Sample(RgbaImage image, int w, int h)
    {
        var source = MemoryMarshal.Cast<byte, uint>(image.Pixels.AsSpan(0, image.Width * image.Height * 4));
        var output = new uint[w * h];
        for (var y = 0; y < h; y++)
        {
            var sy = Math.Min(image.Height - 1, (int)((y + 0.5) * image.Height / h));
            for (var x = 0; x < w; x++)
            {
                var sx = Math.Min(image.Width - 1, (int)((x + 0.5) * image.Width / w));
                var v = source[sy * image.Width + sx];
                output[y * w + x] = v >> 24 == 0 ? 0 : v;
            }
        }
        return output;
    }

    public static ContentClass Decide(Metrics m)
    {
        if (m.FlatRatio < 0.45) return ContentClass.PhotoLike;
        if (m.UniqueColors <= 4096 || m.HistogramPeak >= 0.5 || m.HardEdgeShare >= 0.3) return ContentClass.UiText;
        return ContentClass.PhotoLike;
    }

    static Metrics Measure(uint[] p, int w, int h)
    {
        var histograms = new int[3, 256];
        foreach (var v in p)
        {
            histograms[0, v & 0xFF]++;
            histograms[1, (v >> 8) & 0xFF]++;
            histograms[2, (v >> 16) & 0xFF]++;
        }
        double total = w * h;
        double sum = 0;
        var bins = new int[256];
        for (var c = 0; c < 3; c++)
        {
            for (var i = 0; i < 256; i++) bins[i] = histograms[c, i];
            Array.Sort(bins);
            long top = 0;
            for (var i = 255; i >= 248; i--) top += bins[i];
            sum += top / total;
        }
        var peak = sum / 3;

        static int Luma(uint v) => (int)((v & 0xFF) * 299 + ((v >> 8) & 0xFF) * 587 + ((v >> 16) & 0xFF) * 114) / 1000;

        var colors = new HashSet<uint>();
        int identical = 0, pairs = 0, edges = 0, hardEdges = 0;
        void Compare(uint v, uint n)
        {
            pairs++;
            if (n == v)
            {
                identical++;
                return;
            }
            var step = Math.Abs(Luma(n) - Luma(v));
            if (step > 8) edges++;
            if (step > 64) hardEdges++;
        }
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var v = p[y * w + x];
                if (colors.Count <= 65_536) colors.Add(v);
                if (x + 1 < w) Compare(v, p[y * w + x + 1]);
                if (y + 1 < h) Compare(v, p[(y + 1) * w + x]);
            }
        }
        return new Metrics(colors.Count, peak, pairs > 0 ? (double)identical / pairs : 1, edges > 0 ? (double)hardEdges / edges : 0);
    }
}
