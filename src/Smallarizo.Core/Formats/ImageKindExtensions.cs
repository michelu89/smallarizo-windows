namespace Smallarizo.Core;

public static class ImageKindExtensions
{
    public static readonly ImageKind[] All = Enum.GetValues<ImageKind>();

    public static string PreferredExtension(this ImageKind kind) => kind switch
    {
        ImageKind.Jpeg => "jpg",
        ImageKind.Png => "png",
        ImageKind.Heic => "heic",
        ImageKind.Webp => "webp",
        ImageKind.Pdf => "pdf",
        ImageKind.Tiff => "tiff",
        ImageKind.Bmp => "bmp",
        ImageKind.Gif => "gif",
        ImageKind.Avif => "avif",
        ImageKind.Jxl => "jxl",
        _ => "svg",
    };

    public static string DisplayName(this ImageKind kind) => kind switch
    {
        ImageKind.Jpeg => "JPEG",
        ImageKind.Png => "PNG",
        ImageKind.Heic => "HEIC",
        ImageKind.Webp => "WebP",
        ImageKind.Pdf => "PDF",
        ImageKind.Tiff => "TIFF",
        ImageKind.Bmp => "BMP",
        ImageKind.Gif => "GIF",
        ImageKind.Avif => "AVIF",
        ImageKind.Jxl => "JPEG XL",
        _ => "SVG",
    };

    public static bool IsLossy(this ImageKind kind) =>
        kind is ImageKind.Jpeg or ImageKind.Heic or ImageKind.Webp or ImageKind.Avif or ImageKind.Jxl;

    public static bool IsImage(this ImageKind kind) => kind != ImageKind.Pdf;

    public static bool IsRaster(this ImageKind kind) => kind is not (ImageKind.Pdf or ImageKind.Svg);

    public static bool IsLosslessSource(this ImageKind kind) =>
        kind is ImageKind.Png or ImageKind.Tiff or ImageKind.Bmp or ImageKind.Gif;

    public static ImageKind? FromExtension(string? extension)
    {
        var ext = (extension ?? "").TrimStart('.').ToLowerInvariant();
        return ext switch
        {
            "jpg" or "jpeg" or "jpe" or "jfif" => ImageKind.Jpeg,
            "png" => ImageKind.Png,
            "heic" or "heif" or "hif" => ImageKind.Heic,
            "webp" => ImageKind.Webp,
            "pdf" => ImageKind.Pdf,
            "tif" or "tiff" => ImageKind.Tiff,
            "bmp" or "dib" => ImageKind.Bmp,
            "gif" => ImageKind.Gif,
            "avif" => ImageKind.Avif,
            "jxl" => ImageKind.Jxl,
            "svg" => ImageKind.Svg,
            _ => null,
        };
    }

    public static ImageKind? FromPath(string path) => FromExtension(Path.GetExtension(path));

    public static readonly string[] SupportedExtensions =
        ["jpg", "jpeg", "jpe", "jfif", "png", "heic", "heif", "hif", "webp", "pdf", "tif", "tiff", "bmp", "dib", "gif", "avif", "jxl", "svg"];

    public static ImageKind? Sniff(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF) return ImageKind.Jpeg;
        if (head.Length >= 8 && head[..8].SequenceEqual((byte[])[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return ImageKind.Png;
        if (head.Length >= 6 && (head[..6].SequenceEqual("GIF87a"u8) || head[..6].SequenceEqual("GIF89a"u8))) return ImageKind.Gif;
        if (head.Length >= 2 && head[0] == 0x42 && head[1] == 0x4D) return ImageKind.Bmp;
        if (head.Length >= 4 && ((head[0] == 0x49 && head[1] == 0x49 && head[2] == 0x2A && head[3] == 0)
            || (head[0] == 0x4D && head[1] == 0x4D && head[2] == 0 && head[3] == 0x2A))) return ImageKind.Tiff;
        if (head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8)) return ImageKind.Webp;
        if (head.Length >= 5 && head[..5].SequenceEqual("%PDF-"u8)) return ImageKind.Pdf;
        if (head.Length >= 2 && head[0] == 0xFF && head[1] == 0x0A) return ImageKind.Jxl;
        if (head.Length >= 12 && head[..12].SequenceEqual((byte[])[0, 0, 0, 0x0C, 0x4A, 0x58, 0x4C, 0x20, 0x0D, 0x0A, 0x87, 0x0A])) return ImageKind.Jxl;
        if (head.Length >= 12 && head[4..8].SequenceEqual("ftyp"u8))
        {
            var brands = head.Length >= 32 ? head[8..32] : head[8..];
            if (ContainsBrand(brands, "avif"u8) || ContainsBrand(brands, "avis"u8)) return ImageKind.Avif;
            if (ContainsBrand(brands, "heic"u8) || ContainsBrand(brands, "heix"u8) || ContainsBrand(brands, "mif1"u8)
                || ContainsBrand(brands, "msf1"u8) || ContainsBrand(brands, "hevc"u8) || ContainsBrand(brands, "heim"u8)
                || ContainsBrand(brands, "heis"u8)) return ImageKind.Heic;
        }
        if (LooksLikeSvg(head)) return ImageKind.Svg;
        return null;
    }

    static bool ContainsBrand(ReadOnlySpan<byte> brands, ReadOnlySpan<byte> brand)
    {
        for (var i = 0; i + 4 <= brands.Length; i += 4)
        {
            if (brands.Slice(i, 4).SequenceEqual(brand)) return true;
        }
        return false;
    }

    static bool LooksLikeSvg(ReadOnlySpan<byte> head)
    {
        var text = System.Text.Encoding.UTF8.GetString(head);
        return text.Contains("<svg", StringComparison.OrdinalIgnoreCase);
    }
}
