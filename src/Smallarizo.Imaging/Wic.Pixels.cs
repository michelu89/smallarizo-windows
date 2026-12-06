using System.Runtime.InteropServices;
using Smallarizo.Imaging.Metadata;
using Windows.Win32;
using Windows.Win32.Graphics.Imaging;

namespace Smallarizo.Imaging;

internal static unsafe partial class Wic
{
    static IWICBitmapSource* ColorTransform(IWICBitmapSource* source, byte[] icc)
    {
        IWICColorContext* from = null;
        IWICColorContext* to = null;
        IWICColorTransform* transform = null;
        try
        {
            Factory->CreateColorContext(&from).ThrowOnFailure();
            Factory->CreateColorContext(&to).ThrowOnFailure();
            fixed (byte* bytes = icc)
            {
                if (from->InitializeFromMemory(bytes, (uint)icc.Length).Failed) return null;
            }
            to->InitializeFromExifColorSpace(1).ThrowOnFailure();
            Factory->CreateColorTransformer(&transform).ThrowOnFailure();
            var format = PInvoke.GUID_WICPixelFormat32bppBGRA;
            if (transform->Initialize(source, from, to, &format).Failed)
            {
                IWICFormatConverter* converter;
                Factory->CreateFormatConverter(&converter).ThrowOnFailure();
                var bgra = PInvoke.GUID_WICPixelFormat32bppBGRA;
                if (converter->Initialize(source, &bgra, WICBitmapDitherType.WICBitmapDitherTypeNone, null, 0,
                        WICBitmapPaletteType.WICBitmapPaletteTypeCustom).Failed
                    || transform->Initialize((IWICBitmapSource*)converter, from, to, &format).Failed)
                {
                    Release(converter);
                    return null;
                }
                Release(converter);
            }
            var result = (IWICBitmapSource*)transform;
            transform = null;
            return result;
        }
        finally
        {
            Release(from);
            Release(to);
            Release(transform);
        }
    }

    static RgbaImage CopyRgba(IWICBitmapSource* source)
    {
        IWICFormatConverter* converter;
        Factory->CreateFormatConverter(&converter).ThrowOnFailure();
        try
        {
            var rgba = PInvoke.GUID_WICPixelFormat32bppRGBA;
            var hr = converter->Initialize(source, &rgba, WICBitmapDitherType.WICBitmapDitherTypeNone, null, 0,
                WICBitmapPaletteType.WICBitmapPaletteTypeCustom);
            if (hr.Failed) throw Failure(hr);
            uint width, height;
            converter->GetSize(&width, &height).ThrowOnFailure();
            var stride = checked((int)width * 4);
            var pixels = GC.AllocateUninitializedArray<byte>(checked(stride * (int)height));
            fixed (byte* buffer = pixels)
            {
                hr = converter->CopyPixels(null, (uint)stride, (uint)pixels.Length, buffer);
                if (hr.Failed) throw Failure(hr);
            }
            return new RgbaImage((int)width, (int)height, pixels);
        }
        finally
        {
            Release(converter);
        }
    }

    public static RgbaImage Scale(RgbaImage image, int width, int height)
    {
        if (width == image.Width && height == image.Height) return image;
        IWICBitmap* bitmap = null;
        IWICBitmapScaler* scaler = null;
        try
        {
            var format = PInvoke.GUID_WICPixelFormat32bppRGBA;
            var premultiplied = Premultiply(image);
            var pformat = PInvoke.GUID_WICPixelFormat32bppPRGBA;
            fixed (byte* pixels = premultiplied)
            {
                Factory->CreateBitmapFromMemory((uint)image.Width, (uint)image.Height, &pformat, (uint)image.Stride,
                    (uint)premultiplied.Length, pixels, &bitmap).ThrowOnFailure();
            }
            Factory->CreateBitmapScaler(&scaler).ThrowOnFailure();
            var mode = width * 2 < image.Width
                ? WICBitmapInterpolationMode.WICBitmapInterpolationModeFant
                : WICBitmapInterpolationMode.WICBitmapInterpolationModeHighQualityCubic;
            scaler->Initialize((IWICBitmapSource*)bitmap, (uint)width, (uint)height, mode).ThrowOnFailure();
            var output = new byte[width * height * 4];
            fixed (byte* buffer = output)
            {
                ((IWICBitmapSource*)scaler)->CopyPixels(null, (uint)(width * 4), (uint)output.Length, buffer).ThrowOnFailure();
            }
            Unpremultiply(output);
            _ = format;
            return new RgbaImage(width, height, output);
        }
        finally
        {
            Release(scaler);
            Release(bitmap);
        }
    }

    static byte[] Premultiply(RgbaImage image)
    {
        var source = image.Pixels;
        var output = new byte[image.Width * image.Height * 4];
        for (var i = 0; i < output.Length; i += 4)
        {
            int a = source[i + 3];
            if (a == 255)
            {
                output[i] = source[i];
                output[i + 1] = source[i + 1];
                output[i + 2] = source[i + 2];
            }
            else if (a != 0)
            {
                output[i] = (byte)((source[i] * a + 127) / 255);
                output[i + 1] = (byte)((source[i + 1] * a + 127) / 255);
                output[i + 2] = (byte)((source[i + 2] * a + 127) / 255);
            }
            output[i + 3] = (byte)a;
        }
        return output;
    }

    static void Unpremultiply(byte[] pixels)
    {
        for (var i = 0; i < pixels.Length; i += 4)
        {
            int a = pixels[i + 3];
            if (a is 255 or 0)
            {
                if (a == 0)
                {
                    pixels[i] = 0;
                    pixels[i + 1] = 0;
                    pixels[i + 2] = 0;
                }
                continue;
            }
            pixels[i] = (byte)Math.Min(255, (pixels[i] * 255 + a / 2) / a);
            pixels[i + 1] = (byte)Math.Min(255, (pixels[i + 1] * 255 + a / 2) / a);
            pixels[i + 2] = (byte)Math.Min(255, (pixels[i + 2] * 255 + a / 2) / a);
        }
    }

    public static RgbaImage ToSrgb(RgbaImage image, byte[]? icc)
    {
        if (icc is not { Length: > 0 } || IccProfile.IsSrgb(icc)) return image;
        IWICBitmap* bitmap = null;
        IWICBitmapSource* transformed = null;
        try
        {
            var bgra = SwapRedBlue(image.Pixels, image.Width * image.Height);
            var format = PInvoke.GUID_WICPixelFormat32bppBGRA;
            fixed (byte* pixels = bgra)
            {
                Factory->CreateBitmapFromMemory((uint)image.Width, (uint)image.Height, &format, (uint)image.Stride,
                    (uint)bgra.Length, pixels, &bitmap).ThrowOnFailure();
            }
            transformed = ColorTransform((IWICBitmapSource*)bitmap, icc);
            if (transformed == null) return image;
            var converted = CopyRgba(transformed);
            for (var i = 3; i < converted.Pixels.Length; i += 4) converted.Pixels[i] = image.Pixels[i];
            return converted;
        }
        catch (COMException)
        {
            return image;
        }
        finally
        {
            Release(transformed);
            Release(bitmap);
        }
    }

    static byte[] SwapRedBlue(byte[] pixels, int count)
    {
        var output = new byte[count * 4];
        for (var i = 0; i < count * 4; i += 4)
        {
            output[i] = pixels[i + 2];
            output[i + 1] = pixels[i + 1];
            output[i + 2] = pixels[i];
            output[i + 3] = pixels[i + 3];
        }
        return output;
    }
}
