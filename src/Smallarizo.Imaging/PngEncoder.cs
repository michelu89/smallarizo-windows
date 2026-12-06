using Smallarizo.Core;

namespace Smallarizo.Imaging;

internal static class PngEncoder
{
    public static Candidate Best(RgbaImage image, EncodeSettings settings, LumaPlane? reference, double threshold)
    {
        var lossless = ImageCodec.Encode(image, ImageKind.Png, null, settings.Metadata);
        var best = new Candidate(lossless, null, 1, 1);
        if (!settings.Palettize) return best;
        var palette = PaletteCandidate(image, settings.Metadata.Dpi, reference, threshold);
        if (palette != null && palette.Data.Length < best.Data.Length) best = palette;
        return best;
    }

    public static Candidate? PaletteCandidate(RgbaImage image, double? dpi, LumaPlane? reference, double threshold)
    {
        var quantized = PaletteQuantizer.Quantize(image);
        var data = IndexedPng.Encode(quantized, dpi);
        if (quantized.IsExact) return new Candidate(data, null, 1, 1);
        var plane = reference ?? QualityGuard.Reference(image.Pixels, image.Width, image.Height, image.Stride);
        var decoded = quantized.ToImage();
        var score = QualityGuard.Ssim(plane, decoded.Pixels, decoded.Width, decoded.Height, decoded.Stride);
        return score >= threshold ? new Candidate(data, null, score, 1) : null;
    }
}
