using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.Imaging;
using Windows.Win32.System.Com;

namespace Smallarizo.Imaging.Svg;

internal static unsafe class SvgRenderer
{
    public static RgbaImage? Render(byte[] svg, float viewportWidth, float viewportHeight, int width, int height)
    {
        ID2D1Factory* factory = null;
        IWICImagingFactory* wic = null;
        IWICBitmap* bitmap = null;
        ID2D1RenderTarget* target = null;
        ID2D1DeviceContext5* context = null;
        ID2D1SvgDocument* document = null;
        IStream* stream = null;
        try
        {
            var factoryId = ID2D1Factory.IID_Guid;
            D2D1_FACTORY_OPTIONS options = default;
            if (PInvoke.D2D1CreateFactory(D2D1_FACTORY_TYPE.D2D1_FACTORY_TYPE_SINGLE_THREADED, &factoryId, &options, (void**)&factory).Failed)
            {
                return null;
            }
            var clsid = PInvoke.CLSID_WICImagingFactory2;
            var iid = IWICImagingFactory.IID_Guid;
            if (PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_INPROC_SERVER, &iid, (void**)&wic).Failed) return null;
            var format = PInvoke.GUID_WICPixelFormat32bppPBGRA;
            if (wic->CreateBitmap((uint)width, (uint)height, &format, WICBitmapCreateCacheOption.WICBitmapCacheOnLoad, &bitmap).Failed) return null;
            var properties = new D2D1_RENDER_TARGET_PROPERTIES
            {
                type = D2D1_RENDER_TARGET_TYPE.D2D1_RENDER_TARGET_TYPE_SOFTWARE,
                pixelFormat = new D2D1_PIXEL_FORMAT
                {
                    format = Windows.Win32.Graphics.Dxgi.Common.DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                    alphaMode = D2D1_ALPHA_MODE.D2D1_ALPHA_MODE_PREMULTIPLIED,
                },
                dpiX = 96,
                dpiY = 96,
            };
            if (factory->CreateWicBitmapRenderTarget(bitmap, &properties, &target).Failed) return null;
            var contextId = ID2D1DeviceContext5.IID_Guid;
            if (((IUnknown*)target)->QueryInterface(&contextId, (void**)&context).Failed) return null;
            fixed (byte* data = svg)
            {
                stream = PInvoke.SHCreateMemStream(data, (uint)svg.Length);
            }
            if (stream == null) return null;
            var viewport = new D2D_SIZE_F { width = viewportWidth, height = viewportHeight };
            if (context->CreateSvgDocument(stream, viewport, &document).Failed) return null;
            target->BeginDraw();
            var white = new D2D1_COLOR_F { r = 1, g = 1, b = 1, a = 1 };
            target->Clear(&white);
            var transform = new D2D_MATRIX_3X2_F();
            transform.Anonymous.Anonymous1.m11 = width / viewportWidth;
            transform.Anonymous.Anonymous1.m22 = height / viewportHeight;
            target->SetTransform(&transform);
            context->DrawSvgDocument(document);
            if (target->EndDraw(null, null).Failed) return null;
            var pixels = new byte[width * height * 4];
            fixed (byte* buffer = pixels)
            {
                if (((IWICBitmapSource*)bitmap)->CopyPixels(null, (uint)(width * 4), (uint)pixels.Length, buffer).Failed) return null;
            }
            for (var i = 0; i < pixels.Length; i += 4)
            {
                (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
                pixels[i + 3] = 255;
            }
            return new RgbaImage(width, height, pixels);
        }
        catch (Exception exception) when (exception is System.Runtime.InteropServices.COMException or InvalidCastException)
        {
            return null;
        }
        finally
        {
            Release(document);
            Release(stream);
            Release(context);
            Release(target);
            Release(bitmap);
            Release(wic);
            Release(factory);
        }
    }

    static void Release<T>(T* pointer) where T : unmanaged
    {
        if (pointer != null) ((IUnknown*)pointer)->Release();
    }

    static HRESULT Ignore(HRESULT value) => value;
}
