using System.Text;
using System.Xml;
using Smallarizo.Core;

namespace Smallarizo.Imaging.Svg;

public sealed class SvgEngine : ICompressionEngine
{
    public const int RenderSide = 512;
    public const double RequiredSimilarity = 0.995;

    public bool Supports(ImageKind kind) => kind == ImageKind.Svg;

    public async Task<CompressionOutput> CompressAsync(Job job, Action<double> progress, Action<int, int> pages, CancellationToken cancellation)
    {
        progress(0.05);
        byte[] original;
        try
        {
            original = await File.ReadAllBytesAsync(job.SourcePath, cancellation).ConfigureAwait(false);
        }
        catch (IOException)
        {
            throw new CompressionException(CompressionError.Unreadable);
        }
        var unchanged = new CompressionOutput(original, ImageKind.Svg, PassThroughReason.AlreadyOptimal);
        var minified = SvgMinifier.Minify(original);
        if (minified == null || minified.Length >= original.Length)
        {
            progress(1);
            return unchanged;
        }
        progress(0.5);
        var similarity = await Task.Run(() => Similarity(original, minified), cancellation).ConfigureAwait(false);
        if (similarity is not >= RequiredSimilarity)
        {
            progress(1);
            return unchanged;
        }
        progress(1);
        var missed = job.ByteBudget is { } budget && minified.Length > budget;
        return new CompressionOutput(minified, ImageKind.Svg, ssim: similarity, missedTarget: missed,
            level: similarity >= 0.9999 ? QualityLevel.Lossless : QualityLevel.NoVisibleDifference);
    }

    public static double? Similarity(byte[] a, byte[] b)
    {
        var first = Render(a);
        var second = Render(b);
        if (first == null || second == null || first.Width != second.Width || first.Height != second.Height) return null;
        var plane = QualityGuard.Reference(first.Pixels, first.Width, first.Height, first.Stride);
        var ssim = QualityGuard.Ssim(plane, second.Pixels, second.Width, second.Height, second.Stride);
        long total = 0;
        for (var i = 0; i < first.Pixels.Length; i++) total += Math.Abs(first.Pixels[i] - second.Pixels[i]);
        var difference = (double)total / first.Pixels.Length;
        return difference <= 1.0 ? ssim : Math.Min(ssim, 0.9);
    }

    public static RgbaImage? Render(byte[] svg, int side = RenderSide)
    {
        var size = IntrinsicSize(svg);
        if (size == null) return null;
        var (width, height) = size.Value;
        var scale = side / Math.Max(width, height);
        var w = Math.Max(1, (int)Math.Round(width * scale));
        var h = Math.Max(1, (int)Math.Round(height * scale));
        return SvgRenderer.Render(svg, (float)width, (float)height, w, h);
    }

    internal static (double Width, double Height)? IntrinsicSize(byte[] svg)
    {
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = XmlReader.Create(new MemoryStream(svg), settings);
            if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "svg") return null;
            var width = Length(reader.GetAttribute("width"));
            var height = Length(reader.GetAttribute("height"));
            var viewBox = SvgMinifier.Numbers(reader.GetAttribute("viewBox") ?? "");
            if (viewBox.Count == 4 && viewBox[2] > 0 && viewBox[3] > 0)
            {
                if (width == null && height == null) return (viewBox[2], viewBox[3]);
                if (width == null) return (height!.Value * viewBox[2] / viewBox[3], height.Value);
                if (height == null) return (width.Value, width.Value * viewBox[3] / viewBox[2]);
            }
            if (width is > 0 && height is > 0) return (width.Value, height.Value);
            return (300, 150);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    static double? Length(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Contains('%')) return null;
        var numbers = SvgMinifier.Numbers(value);
        if (numbers.Count == 0 || numbers[0] <= 0) return null;
        var unit = value.Trim().ToLowerInvariant();
        var factor = unit.EndsWith("mm", StringComparison.Ordinal) ? 96 / 25.4
            : unit.EndsWith("cm", StringComparison.Ordinal) ? 96 / 2.54
            : unit.EndsWith("in", StringComparison.Ordinal) ? 96
            : unit.EndsWith("pt", StringComparison.Ordinal) ? 96 / 72.0
            : 1;
        return numbers[0] * factor;
    }

    internal static string Describe(byte[] svg) => Encoding.UTF8.GetString(svg, 0, Math.Min(svg.Length, 64));
}
