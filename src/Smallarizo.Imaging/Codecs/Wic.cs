using System.Runtime.InteropServices;
using Smallarizo.Core;
using Smallarizo.Imaging.Metadata;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Imaging;
using Windows.Win32.System.Com;
using Windows.Win32.System.Com.StructuredStorage;
using Windows.Win32.System.Variant;

namespace Smallarizo.Imaging;

internal static unsafe partial class Wic
{
    const uint ComponentNotFound = 0x88982F50;
    const uint UnsupportedOperation = 0x88982F81;
    const uint CodecNotFound = 0xC00D5212;

    static readonly Lazy<nint> factory = new(CreateFactory, LazyThreadSafetyMode.ExecutionAndPublication);

    static IWICImagingFactory* Factory => (IWICImagingFactory*)factory.Value;

    static nint CreateFactory()
    {
        IWICImagingFactory* created;
        var clsid = PInvoke.CLSID_WICImagingFactory2;
        var iid = IWICImagingFactory.IID_Guid;
        PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_INPROC_SERVER, &iid, (void**)&created).ThrowOnFailure();
        return (nint)created;
    }

    static void Release<T>(T* pointer) where T : unmanaged
    {
        if (pointer != null) ((IUnknown*)pointer)->Release();
    }

    internal static CompressionException Failure(HRESULT hr)
    {
        var code = (uint)hr.Value;
        if (code is ComponentNotFound or CodecNotFound) return new CompressionException(CompressionError.CodecMissing);
        return new CompressionException(CompressionError.Unreadable);
    }

    public static bool HasDecoder(Guid container)
    {
        IWICBitmapDecoder* decoder = null;
        var hr = Factory->CreateDecoder(&container, null, &decoder);
        Release(decoder);
        return hr.Succeeded;
    }

    sealed class Opened : IDisposable
    {
        public IWICBitmapDecoder* Decoder;
        public IWICBitmapFrameDecode* Frame;
        public IWICStream* Stream;
        public GCHandle Pin;

        public void Dispose()
        {
            Release(Frame);
            Release(Decoder);
            Release(Stream);
            if (Pin.IsAllocated) Pin.Free();
            Frame = null;
            Decoder = null;
            Stream = null;
        }
    }

    static Opened OpenFile(string path)
    {
        var opened = new Opened();
        fixed (char* name = path)
        {
            IWICBitmapDecoder* decoder;
            var hr = Factory->CreateDecoderFromFilename(name, null, GENERIC_ACCESS_RIGHTS.GENERIC_READ,
                WICDecodeOptions.WICDecodeMetadataCacheOnDemand, &decoder);
            if (hr.Failed) throw Failure(hr);
            opened.Decoder = decoder;
        }
        return LoadFrame(opened);
    }

    static Opened OpenBytes(byte[] data)
    {
        var opened = new Opened { Pin = GCHandle.Alloc(data, GCHandleType.Pinned) };
        try
        {
            IWICStream* stream;
            Factory->CreateStream(&stream).ThrowOnFailure();
            opened.Stream = stream;
            stream->InitializeFromMemory((byte*)opened.Pin.AddrOfPinnedObject(), (uint)data.Length).ThrowOnFailure();
            IWICBitmapDecoder* decoder;
            var hr = Factory->CreateDecoderFromStream((IStream*)stream, null, WICDecodeOptions.WICDecodeMetadataCacheOnDemand, &decoder);
            if (hr.Failed) throw Failure(hr);
            opened.Decoder = decoder;
            return LoadFrame(opened);
        }
        catch
        {
            opened.Dispose();
            throw;
        }
    }

    static Opened LoadFrame(Opened opened)
    {
        try
        {
            IWICBitmapFrameDecode* frame;
            var hr = opened.Decoder->GetFrame(0, &frame);
            if (hr.Failed) throw Failure(hr);
            opened.Frame = frame;
            return opened;
        }
        catch
        {
            opened.Dispose();
            throw;
        }
    }

    static WicSourceInfo Describe(Opened opened)
    {
        Guid container;
        opened.Decoder->GetContainerFormat(&container).ThrowOnFailure();
        uint frames;
        if (opened.Decoder->GetFrameCount(&frames).Failed) frames = 1;
        uint width, height;
        var hr = opened.Frame->GetSize(&width, &height);
        if (hr.Failed || width == 0 || height == 0) throw Failure(hr);
        double dpiX = 0, dpiY = 0;
        opened.Frame->GetResolution(&dpiX, &dpiY);
        return new WicSourceInfo
        {
            Container = container,
            Width = (int)width,
            Height = (int)height,
            Frames = (int)Math.Max(frames, 1),
            Orientation = ReadOrientation(opened.Frame),
            Dpi = dpiX > 0 && Math.Abs(dpiX - 96) > 0.01 || HasExplicitResolution(container) ? dpiX : null,
            Icc = ReadIcc(opened.Frame),
        };
    }

    static bool HasExplicitResolution(Guid container) => container == PInvoke.GUID_ContainerFormatTiff;

    public static WicSourceInfo Inspect(string path)
    {
        using var opened = OpenFile(path);
        return Describe(opened);
    }

    public static (WicSourceInfo Info, RgbaImage Image) DecodeFile(string path, int? maxLongEdge, bool toSrgb, int? orientationOverride = null)
    {
        using var opened = OpenFile(path);
        var info = Describe(opened);
        var orientation = orientationOverride ?? info.Orientation;
        return (info, Render(opened, info, maxLongEdge, toSrgb, orientation));
    }

    public static RgbaImage? DecodeBytes(byte[] data, int? maxLongEdge = null)
    {
        try
        {
            using var opened = OpenBytes(data);
            var info = Describe(opened);
            return Render(opened, info, maxLongEdge, false, 1);
        }
        catch (CompressionException)
        {
            return null;
        }
        catch (COMException)
        {
            return null;
        }
    }

    public static WicSourceInfo? InspectBytes(byte[] data)
    {
        try
        {
            using var opened = OpenBytes(data);
            return Describe(opened);
        }
        catch (CompressionException)
        {
            return null;
        }
    }

    static RgbaImage Render(Opened opened, WicSourceInfo info, int? maxLongEdge, bool toSrgb, int orientation)
    {
        var source = (IWICBitmapSource*)opened.Frame;
        source->AddRef();
        try
        {
            var target = Math.Min(info.LongEdge, Math.Max(1, maxLongEdge ?? info.LongEdge));
            if (target < info.LongEdge)
            {
                var scale = (double)target / info.LongEdge;
                var w = Math.Max(1, (int)Math.Round(info.Width * scale, MidpointRounding.AwayFromZero));
                var h = Math.Max(1, (int)Math.Round(info.Height * scale, MidpointRounding.AwayFromZero));
                IWICBitmapScaler* scaler;
                Factory->CreateBitmapScaler(&scaler).ThrowOnFailure();
                var hr = scaler->Initialize(source, (uint)w, (uint)h, WICBitmapInterpolationMode.WICBitmapInterpolationModeHighQualityCubic);
                if (hr.Failed)
                {
                    Release(scaler);
                    throw Failure(hr);
                }
                Release(source);
                source = (IWICBitmapSource*)scaler;
            }
            if (orientation is >= 2 and <= 8)
            {
                IWICBitmapFlipRotator* rotator;
                Factory->CreateBitmapFlipRotator(&rotator).ThrowOnFailure();
                var hr = rotator->Initialize(source, TransformFor(orientation));
                if (hr.Failed)
                {
                    Release(rotator);
                    throw Failure(hr);
                }
                Release(source);
                source = (IWICBitmapSource*)rotator;
            }
            if (toSrgb && info.Icc is { Length: > 0 } icc && !IccProfile.IsSrgb(icc))
            {
                var transformed = ColorTransform(source, icc);
                if (transformed != null)
                {
                    Release(source);
                    source = transformed;
                }
            }
            return CopyRgba(source);
        }
        finally
        {
            Release(source);
        }
    }

    static WICBitmapTransformOptions TransformFor(int orientation) => orientation switch
    {
        2 => WICBitmapTransformOptions.WICBitmapTransformFlipHorizontal,
        3 => WICBitmapTransformOptions.WICBitmapTransformRotate180,
        4 => WICBitmapTransformOptions.WICBitmapTransformFlipVertical,
        5 => WICBitmapTransformOptions.WICBitmapTransformRotate90 | WICBitmapTransformOptions.WICBitmapTransformFlipHorizontal,
        6 => WICBitmapTransformOptions.WICBitmapTransformRotate90,
        7 => WICBitmapTransformOptions.WICBitmapTransformRotate270 | WICBitmapTransformOptions.WICBitmapTransformFlipHorizontal,
        8 => WICBitmapTransformOptions.WICBitmapTransformRotate270,
        _ => WICBitmapTransformOptions.WICBitmapTransformRotate0,
    };

    static int ReadOrientation(IWICBitmapFrameDecode* frame)
    {
        IWICMetadataQueryReader* reader;
        if (frame->GetMetadataQueryReader(&reader).Failed || reader == null) return 1;
        try
        {
            PROPVARIANT value = default;
            fixed (char* name = "System.Photo.Orientation")
            {
                if (reader->GetMetadataByName(name, &value).Failed) return 1;
            }
            var result = 1;
            var vt = value.Anonymous.Anonymous.vt;
            if (vt == VARENUM.VT_UI2) result = value.Anonymous.Anonymous.Anonymous.uiVal;
            else if (vt == VARENUM.VT_UI4) result = (int)value.Anonymous.Anonymous.Anonymous.ulVal;
            else if (vt == VARENUM.VT_I4) result = value.Anonymous.Anonymous.Anonymous.lVal;
            PInvoke.PropVariantClear(&value);
            return result is >= 1 and <= 8 ? result : 1;
        }
        finally
        {
            Release(reader);
        }
    }

    static byte[]? ReadIcc(IWICBitmapFrameDecode* frame)
    {
        uint count;
        if (frame->GetColorContexts(0, null, &count).Failed || count == 0) return null;
        var contexts = stackalloc IWICColorContext*[(int)count];
        for (var i = 0; i < count; i++) Factory->CreateColorContext(&contexts[i]).ThrowOnFailure();
        try
        {
            uint actual;
            if (frame->GetColorContexts(count, contexts, &actual).Failed) return null;
            for (var i = 0; i < actual; i++)
            {
                WICColorContextType type;
                if (contexts[i]->GetType(&type).Failed || type != WICColorContextType.WICColorContextProfile) continue;
                uint size;
                if (contexts[i]->GetProfileBytes(0, null, &size).Failed || size == 0) continue;
                var bytes = new byte[size];
                fixed (byte* buffer = bytes)
                {
                    if (contexts[i]->GetProfileBytes(size, buffer, &size).Failed) continue;
                }
                return bytes;
            }
            return null;
        }
        finally
        {
            for (var i = 0; i < count; i++) Release(contexts[i]);
        }
    }
}
