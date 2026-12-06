using System.Runtime.InteropServices;
using Smallarizo.Core;
using Windows.Win32;
using Windows.Win32.Graphics.Imaging;
using Windows.Win32.System.Com;
using Windows.Win32.System.Com.StructuredStorage;
using Windows.Win32.System.Variant;

namespace Smallarizo.Imaging;

internal static unsafe partial class Wic
{
    public static byte[] Encode(RgbaImage image, Guid container, bool lzw)
    {
        IStream* stream = PInvoke.SHCreateMemStream(null, 0);
        if (stream == null) throw new CompressionException(CompressionError.EncodingFailed);
        IWICBitmapEncoder* encoder = null;
        IWICBitmapFrameEncode* frame = null;
        IPropertyBag2* bag = null;
        try
        {
            Factory->CreateEncoder(&container, null, &encoder).ThrowOnFailure();
            encoder->Initialize(stream, WICBitmapEncoderCacheOption.WICBitmapEncoderNoCache).ThrowOnFailure();
            encoder->CreateNewFrame(&frame, &bag).ThrowOnFailure();
            if (lzw && bag != null)
            {
                fixed (char* name = "TiffCompressionMethod")
                {
                    PROPBAG2 option = default;
                    option.pstrName = name;
                    VARIANT value = default;
                    value.Anonymous.Anonymous.vt = VARENUM.VT_UI1;
                    value.Anonymous.Anonymous.Anonymous.bVal = (byte)WICTiffCompressionOption.WICTiffCompressionLZW;
                    bag->Write(1, &option, &value);
                }
            }
            frame->Initialize(bag).ThrowOnFailure();
            frame->SetSize((uint)image.Width, (uint)image.Height).ThrowOnFailure();
            if (container == PInvoke.GUID_ContainerFormatGif)
            {
                WriteIndexed(frame, image);
                frame->Commit().ThrowOnFailure();
                encoder->Commit().ThrowOnFailure();
                return ReadAll(stream);
            }
            var alpha = image.HasTransparency;
            var wanted = alpha ? PInvoke.GUID_WICPixelFormat32bppBGRA : PInvoke.GUID_WICPixelFormat24bppBGR;
            var format = wanted;
            frame->SetPixelFormat(&format).ThrowOnFailure();
            var count = image.Width * image.Height;
            byte[] data;
            int stride;
            if (format == PInvoke.GUID_WICPixelFormat24bppBGR)
            {
                stride = (image.Width * 3 + 3) & ~3;
                data = new byte[stride * image.Height];
                for (var y = 0; y < image.Height; y++)
                {
                    for (var x = 0; x < image.Width; x++)
                    {
                        var s = (y * image.Width + x) * 4;
                        var d = y * stride + x * 3;
                        data[d] = image.Pixels[s + 2];
                        data[d + 1] = image.Pixels[s + 1];
                        data[d + 2] = image.Pixels[s];
                    }
                }
            }
            else
            {
                stride = image.Stride;
                data = SwapRedBlue(image.Pixels, count);
            }
            fixed (byte* pixels = data)
            {
                frame->WritePixels((uint)image.Height, (uint)stride, (uint)data.Length, pixels).ThrowOnFailure();
            }
            frame->Commit().ThrowOnFailure();
            encoder->Commit().ThrowOnFailure();
            return ReadAll(stream);
        }
        catch (COMException)
        {
            throw new CompressionException(CompressionError.EncodingFailed);
        }
        finally
        {
            Release(bag);
            Release(frame);
            Release(encoder);
            Release(stream);
        }
    }

    static void WriteIndexed(IWICBitmapFrameEncode* frame, RgbaImage image)
    {
        var quantized = PaletteQuantizer.Quantize(image);
        var colors = new uint[quantized.Palette.Length];
        for (var i = 0; i < colors.Length; i++)
        {
            var rgba = quantized.Palette[i];
            uint r = rgba & 0xFF, g = (rgba >> 8) & 0xFF, b = (rgba >> 16) & 0xFF, a = rgba >> 24;
            colors[i] = (a << 24) | (r << 16) | (g << 8) | b;
        }
        IWICPalette* palette = null;
        try
        {
            Factory->CreatePalette(&palette).ThrowOnFailure();
            fixed (uint* entries = colors)
            {
                palette->InitializeCustom(entries, (uint)colors.Length).ThrowOnFailure();
            }
            var format = PInvoke.GUID_WICPixelFormat8bppIndexed;
            frame->SetPixelFormat(&format).ThrowOnFailure();
            if (format != PInvoke.GUID_WICPixelFormat8bppIndexed) throw new CompressionException(CompressionError.EncodingFailed);
            frame->SetPalette(palette).ThrowOnFailure();
            fixed (byte* indices = quantized.Indices)
            {
                frame->WritePixels((uint)image.Height, (uint)image.Width, (uint)quantized.Indices.Length, indices).ThrowOnFailure();
            }
        }
        finally
        {
            Release(palette);
        }
    }

    static byte[] ReadAll(IStream* stream)
    {
        STATSTG stat;
        stream->Stat(&stat, (uint)STATFLAG.STATFLAG_NONAME).ThrowOnFailure();
        var length = checked((int)stat.cbSize);
        var output = new byte[length];
        long position;
        stream->Seek(0, SeekOrigin.Begin, (ulong*)&position).ThrowOnFailure();
        fixed (byte* buffer = output)
        {
            uint read;
            stream->Read(buffer, (uint)length, &read).ThrowOnFailure();
        }
        return output;
    }
}
