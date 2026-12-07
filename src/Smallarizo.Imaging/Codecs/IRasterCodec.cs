using Smallarizo.Core;

namespace Smallarizo.Imaging;

internal interface IRasterCodec
{
    RgbaImage Render(RgbaImage image, double scale, bool flattenAlpha);

    byte[] Encode(RgbaImage image, ImageKind kind, double? quality, EncodeMetadata metadata);

    Candidate Lossless(RgbaImage image, EncodeSettings settings, LumaPlane? reference, double threshold);

    byte[] Finish(byte[] data, ImageKind kind);

    double? Measure(LumaPlane reference, byte[] data);
}

internal sealed class NativeRasterCodec : IRasterCodec
{
    public static readonly NativeRasterCodec Instance = new();

    public RgbaImage Render(RgbaImage image, double scale, bool flattenAlpha) => ImageCodec.Render(image, scale, flattenAlpha);

    public byte[] Encode(RgbaImage image, ImageKind kind, double? quality, EncodeMetadata metadata) => ImageCodec.Encode(image, kind, quality, metadata);

    public Candidate Lossless(RgbaImage image, EncodeSettings settings, LumaPlane? reference, double threshold)
    {
        var lossless = new Candidate(ImageCodec.Encode(image, settings.Kind, null, settings.Metadata), null, 1, 1);
        if (settings.Kind != ImageKind.Png || !settings.Palettize) return lossless;
        var palette = PaletteCandidate(image, settings.Metadata, reference, threshold);
        return palette != null && palette.Data.Length < lossless.Data.Length ? palette : lossless;
    }

    public byte[] Finish(byte[] data, ImageKind kind) => kind == ImageKind.Png ? ImageCodec.Oxipng(data) : data;

    public double? Measure(LumaPlane reference, byte[] data)
    {
        var decoded = ImageCodec.DecodeBytes(data);
        return decoded == null ? null : QualityGuard.Ssim(reference, decoded.Pixels, decoded.Width, decoded.Height, decoded.Stride);
    }

    internal static Candidate? PaletteCandidate(RgbaImage image, EncodeMetadata metadata, LumaPlane? reference, double threshold)
    {
        var quantized = PaletteQuantizer.Quantize(image);
        var data = IndexedPng.Encode(quantized, metadata.Dpi, metadata.Icc, metadata.Exif);
        if (quantized.IsExact) return new Candidate(data, null, 1, 1);
        var plane = reference ?? QualityGuard.Reference(image.Pixels, image.Width, image.Height, image.Stride);
        var decoded = quantized.ToImage();
        var score = QualityGuard.Ssim(plane, decoded.Pixels, decoded.Width, decoded.Height, decoded.Stride);
        return score >= threshold ? new Candidate(data, null, score, 1) : null;
    }
}
