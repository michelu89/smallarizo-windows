using Smallarizo.Core;
using Smallarizo.Imaging.Metadata;
using Smallarizo.Imaging.Native;
using Windows.Win32;

namespace Smallarizo.Imaging;

public static unsafe class ImageCodec
{
    public static bool HeicReadable => heic.Value;

    static readonly Lazy<bool> heic = new(() => Wic.HasDecoder(PInvoke.GUID_ContainerFormatHeif));

    public static bool CanEncode(ImageKind kind) => kind switch
    {
        ImageKind.Jpeg or ImageKind.Webp => SmzNative.IsAvailable,
        ImageKind.Png or ImageKind.Tiff or ImageKind.Bmp or ImageKind.Gif => true,
        _ => false,
    };

    public static SourceImage Open(string path, ImageKind kind)
    {
        switch (kind)
        {
            case ImageKind.Webp:
            case ImageKind.Avif:
            case ImageKind.Jxl:
                return OpenNative(path, kind);
            default:
                return OpenWic(path, kind);
        }
    }

    static SourceImage OpenWic(string path, ImageKind kind)
    {
        var info = Wic.Inspect(path);
        ContainerMetadata container = new();
        byte[]? head = null;
        if (kind is ImageKind.Jpeg or ImageKind.Png or ImageKind.Heic or ImageKind.Tiff)
        {
            head = File.ReadAllBytes(path);
            container = kind switch
            {
                ImageKind.Jpeg => JpegFile.Read(head),
                ImageKind.Png => PngFile.Read(head),
                ImageKind.Heic => new ContainerMetadata { Exif = HeifFile.Exif(head) },
                _ => new ContainerMetadata { Exif = head },
            };
        }
        var exif = container.Exif != null ? ExifCodec.Parse(container.Exif) : null;
        var orientation = info.Orientation != 1 ? info.Orientation : exif?.Orientation ?? 1;
        if (kind == ImageKind.Png) orientation = 1;
        return new SourceImage
        {
            Path = path,
            Kind = kind,
            Width = info.Width,
            Height = info.Height,
            Frames = container.IsAnimated ? Math.Max(info.Frames, 2) : info.Frames,
            Orientation = orientation,
            Dpi = container.Dpi ?? info.Dpi,
            Icc = info.Icc ?? container.Icc,
            Exif = exif,
            Iptc = container.Iptc,
        };
    }

    static SourceImage OpenNative(string path, ImageKind kind)
    {
        if (!SmzNative.IsAvailable) throw new CompressionException(CompressionError.CodecMissing);
        var bytes = File.ReadAllBytes(path);
        SmzDecoded decoded = default;
        int status;
        ContainerMetadata container = new();
        int width, height, frames;
        fixed (byte* data = bytes)
        {
            switch (kind)
            {
                case ImageKind.Webp:
                    int w, h, alpha, animated;
                    status = SmzNative.WebpFeatures(data, (nuint)bytes.Length, &w, &h, &alpha, &animated);
                    decoded.Width = w;
                    decoded.Height = h;
                    decoded.Frames = animated != 0 ? 2 : 1;
                    container = RiffFile.ReadWebp(bytes);
                    break;
                case ImageKind.Avif:
                    status = SmzNative.AvifDecode(data, (nuint)bytes.Length, 0, &decoded);
                    container.Exif = HeifFile.Exif(bytes);
                    break;
                default:
                    status = SmzNative.JxlDecode(data, (nuint)bytes.Length, 0, &decoded);
                    break;
            }
            width = decoded.Width;
            height = decoded.Height;
            frames = decoded.Frames;
            if (decoded.Icc != null && decoded.IccLength > 0) container.Icc = new ReadOnlySpan<byte>(decoded.Icc, (int)decoded.IccLength).ToArray();
            if (container.Exif == null && decoded.Exif != null && decoded.ExifLength > 0)
            {
                container.Exif = new ReadOnlySpan<byte>(decoded.Exif, (int)decoded.ExifLength).ToArray();
            }
            SmzNative.Release(&decoded);
        }
        if (status != 0 || width <= 0 || height <= 0) throw new CompressionException(CompressionError.Unreadable);
        var exif = container.Exif != null ? ExifCodec.Parse(container.Exif) : null;
        return new SourceImage
        {
            Path = path,
            Kind = kind,
            Width = width,
            Height = height,
            Frames = Math.Max(1, frames),
            Orientation = kind == ImageKind.Webp ? exif?.Orientation ?? 1 : 1,
            Icc = container.Icc,
            Exif = exif,
            Bytes = bytes,
            Native = true,
        };
    }

    public static (RgbaImage Image, byte[]? Icc) Decode(SourceImage source, int? maxLongEdge, bool toSrgb)
    {
        if (!source.Native)
        {
            var (_, image) = Wic.DecodeFile(source.Path, maxLongEdge, toSrgb, source.Orientation);
            return (image, toSrgb ? null : source.Icc);
        }
        var bytes = source.Bytes ?? File.ReadAllBytes(source.Path);
        SmzDecoded decoded = default;
        int status;
        RgbaImage result;
        byte[]? icc;
        fixed (byte* data = bytes)
        {
            status = source.Kind switch
            {
                ImageKind.Webp => SmzNative.WebpDecode(data, (nuint)bytes.Length, &decoded),
                ImageKind.Avif => SmzNative.AvifDecode(data, (nuint)bytes.Length, 1, &decoded),
                _ => SmzNative.JxlDecode(data, (nuint)bytes.Length, 1, &decoded),
            };
            try
            {
                if (status != 0 || decoded.Pixels == null) throw new CompressionException(CompressionError.Unreadable);
                var count = checked(decoded.Width * decoded.Height * 4);
                var pixels = new ReadOnlySpan<byte>(decoded.Pixels, count).ToArray();
                result = new RgbaImage(decoded.Width, decoded.Height, pixels);
                icc = decoded.Icc != null ? new ReadOnlySpan<byte>(decoded.Icc, (int)decoded.IccLength).ToArray() : source.Icc;
                if (source.Kind == ImageKind.Avif) result = result.Transformed(decoded.Rotation, decoded.Mirror);
            }
            finally
            {
                SmzNative.Release(&decoded);
            }
        }
        if (source.Kind == ImageKind.Webp) result = result.Oriented(source.Orientation);
        if (maxLongEdge is { } cap && cap < result.LongEdge)
        {
            var scale = (double)cap / result.LongEdge;
            result = Wic.Scale(result, Math.Max(1, (int)Math.Round(result.Width * scale)), Math.Max(1, (int)Math.Round(result.Height * scale)));
        }
        if (toSrgb && icc != null)
        {
            result = Wic.ToSrgb(result, icc);
            icc = null;
        }
        return (result, icc);
    }

    public static RgbaImage? DecodeBytes(byte[] data, int? maxLongEdge = null)
    {
        if (ImageKindExtensions.Sniff(data) == ImageKind.Webp) return DecodeWebp(data);
        return Wic.DecodeBytes(data, maxLongEdge);
    }

    static RgbaImage? DecodeWebp(byte[] bytes)
    {
        if (!SmzNative.IsAvailable) return null;
        SmzDecoded decoded = default;
        fixed (byte* data = bytes)
        {
            var status = SmzNative.WebpDecode(data, (nuint)bytes.Length, &decoded);
            try
            {
                if (status != 0 || decoded.Pixels == null) return null;
                var pixels = new ReadOnlySpan<byte>(decoded.Pixels, decoded.Width * decoded.Height * 4).ToArray();
                return new RgbaImage(decoded.Width, decoded.Height, pixels);
            }
            finally
            {
                SmzNative.Release(&decoded);
            }
        }
    }

    public static RgbaImage Render(RgbaImage image, double scale, bool flattenAlpha)
    {
        var width = Math.Max(1, (int)Math.Round(image.Width * scale, MidpointRounding.AwayFromZero));
        var height = Math.Max(1, (int)Math.Round(image.Height * scale, MidpointRounding.AwayFromZero));
        var scaled = width == image.Width && height == image.Height ? image : Wic.Scale(image, width, height);
        return flattenAlpha ? scaled.FlattenedOnWhite() : scaled;
    }

    public static byte[] EncodeJpeg(RgbaImage image, double quality, byte[]? icc)
    {
        var q = (int)Math.Round(Math.Clamp(quality, 0, 1) * 100, MidpointRounding.AwayFromZero);
        var subsampling = quality >= 0.9 ? 0 : 2;
        var gray = IsGray(image);
        byte* output = null;
        nuint length = 0;
        int status;
        var pixels = gray ? ToGray(image) : image.Pixels;
        fixed (byte* px = pixels)
        fixed (byte* profile = icc)
        {
            status = SmzNative.JpegEncode(px, image.Width, image.Height, gray ? image.Width : image.Stride, gray ? 2 : 0, Math.Max(q, 1),
                subsampling, 0, icc is { Length: > 0 } ? profile : null, (nuint)(icc?.Length ?? 0), &output, &length);
        }
        if (status != 0) throw new CompressionException(CompressionError.EncodingFailed);
        return SmzNative.TakeBytes(output, length);
    }

    static bool IsGray(RgbaImage image)
    {
        var p = image.Pixels;
        for (var i = 0; i < image.Width * image.Height * 4; i += 4)
        {
            if (p[i] != p[i + 1] || p[i + 1] != p[i + 2]) return false;
        }
        return true;
    }

    static byte[] ToGray(RgbaImage image)
    {
        var output = new byte[image.Width * image.Height];
        for (var i = 0; i < output.Length; i++) output[i] = image.Pixels[i * 4];
        return output;
    }

    public static byte[] EncodeWebp(RgbaImage image, double quality, bool lossless = false)
    {
        byte* output = null;
        nuint length = 0;
        int status;
        fixed (byte* px = image.Pixels)
        {
            status = SmzNative.WebpEncode(px, image.Width, image.Height, image.Stride, (float)(Math.Clamp(quality, 0, 1) * 100),
                lossless ? 1 : 0, 4, &output, &length);
        }
        if (status != 0) throw new CompressionException(CompressionError.EncodingFailed);
        return SmzNative.TakeBytes(output, length);
    }

    public static byte[] Encode(RgbaImage image, ImageKind kind, double? quality, EncodeMetadata metadata)
    {
        switch (kind)
        {
            case ImageKind.Jpeg:
                var jpeg = EncodeJpeg(image, quality ?? 0.85, metadata.Icc);
                return JpegFile.Embed(jpeg, metadata.Exif, metadata.Iptc, metadata.Dpi);
            case ImageKind.Webp:
                return EncodeWebp(image, quality ?? 0.8);
            case ImageKind.Png:
                return PngWriter.Encode(image, metadata.Icc, metadata.Dpi, metadata.Exif);
            case ImageKind.Tiff:
                return Wic.Encode(image, PInvoke.GUID_ContainerFormatTiff, true);
            case ImageKind.Bmp:
                return Wic.Encode(image, PInvoke.GUID_ContainerFormatBmp, false);
            case ImageKind.Gif:
                return Wic.Encode(image, PInvoke.GUID_ContainerFormatGif, false);
            default:
                throw new CompressionException(CompressionError.Unsupported);
        }
    }

    public static byte[] Oxipng(byte[] png, byte level = 2)
    {
        if (!SmzNative.IsAvailable) return png;
        byte* output = null;
        nuint length = 0;
        int status;
        fixed (byte* input = png)
        {
            status = SmzNative.Oxipng(input, (nuint)png.Length, level, &output, &length);
        }
        if (status != 0 || output == null) return png;
        try
        {
            return (int)length < png.Length ? new ReadOnlySpan<byte>(output, (int)length).ToArray() : png;
        }
        finally
        {
            SmzNative.OxipngRelease(output, length);
        }
    }
}
