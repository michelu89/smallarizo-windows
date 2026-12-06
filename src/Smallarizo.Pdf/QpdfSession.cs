using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Smallarizo.Core;
using Smallarizo.Imaging;
using Smallarizo.Imaging.Native;

namespace Smallarizo.Pdf;

internal sealed unsafe class QpdfSession : IDisposable
{
    nint handle;

    QpdfSession(nint handle) => this.handle = handle;

    public static QpdfSession Open(string path, string? password)
    {
        if (!SmzNative.IsAvailable) throw new CompressionException(CompressionError.CodecMissing);
        int needsPassword = 0;
        var error = stackalloc byte[512];
        var opened = SmzNative.PdfOpen(path, string.IsNullOrEmpty(password) ? null : password, &needsPassword, error, 512);
        if (opened == 0)
        {
            if (needsPassword != 0)
            {
                throw new CompressionException(string.IsNullOrEmpty(password) ? CompressionError.PasswordRequired : CompressionError.WrongPassword);
            }
            throw new CompressionException(CompressionError.Unreadable);
        }
        return new QpdfSession(opened);
    }

    public bool IsEncrypted => SmzNative.PdfIsEncrypted(handle) != 0;

    public int PageCount => SmzNative.PdfPageCount(handle);

    public void Dispose()
    {
        if (handle != 0) SmzNative.PdfClose(handle);
        handle = 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void ReportPage(void* context, int page, int pages)
    {
        if (GCHandle.FromIntPtr((nint)context).Target is Action<int, int> report) report(page, pages);
    }

    public byte[] Optimize(double dpi, double quality, Action<double> progress, Action<int, int> pages, CancellationToken cancellation)
    {
        var reporter = GCHandle.Alloc(pages);
        int count;
        try
        {
            count = SmzNative.PdfScan(handle, &ReportPage, (void*)GCHandle.ToIntPtr(reporter));
        }
        finally
        {
            reporter.Free();
        }
        progress(0.3);
        for (var index = 0; index < count; index++)
        {
            cancellation.ThrowIfCancellationRequested();
            progress(0.3 + 0.6 * index / Math.Max(count, 1));
            SmzPdfImageInfo info;
            if (SmzNative.PdfImageInfo(handle, index, &info) != 0 || info.KeepUntouched != 0) continue;
            Process(index, info, dpi, quality);
        }
        SmzNative.PdfMergeDuplicateImages(handle);
        var folder = Path.Combine(Path.GetTempPath(), "Smallarizo", "work");
        Directory.CreateDirectory(folder);
        var output = Path.Combine(folder, $"smz-{Guid.NewGuid():N}.pdf");
        try
        {
            var error = stackalloc byte[512];
            if (SmzNative.PdfWrite(handle, output, error, 512) != 0) throw new CompressionException(CompressionError.EncodingFailed);
            return File.ReadAllBytes(output);
        }
        finally
        {
            try
            {
                File.Delete(output);
            }
            catch (IOException)
            {
            }
        }
    }

    void Process(int index, SmzPdfImageInfo info, double dpi, double quality)
    {
        int width = info.Width, height = info.Height, components = info.Components;
        var scale = info.EffectiveDpi > dpi * 1.15 ? dpi / info.EffectiveDpi : 1;
        var newWidth = Math.Max(1, (int)Math.Round(width * scale, MidpointRounding.AwayFromZero));
        var newHeight = Math.Max(1, (int)Math.Round(height * scale, MidpointRounding.AwayFromZero));
        var resized = newWidth < width;
        if (!resized && info.IsJpeg != 0) return;
        if (!resized && info.EncodedLength < 50_000) return;
        var pixels = Samples(index, false);
        if (pixels == null || pixels.Length < width * height * components) return;

        if (components == 4)
        {
            if (!resized) return;
            pixels = PixelScaler.Scale(pixels, width, height, 4, newWidth, newHeight);
            fixed (byte* p = pixels) SmzNative.PdfReplaceWithRaw(handle, index, p, (nuint)pixels.Length, newWidth, newHeight);
        }
        else
        {
            if (resized) pixels = PixelScaler.Scale(pixels, width, height, components, newWidth, newHeight);
            var outComponents = components;
            if (components == 3 && PixelScaler.IsGreyscale(pixels))
            {
                pixels = PixelScaler.ToGrey(pixels);
                outComponents = 1;
            }
            var image = PixelScaler.ToImage(pixels, newWidth, newHeight, outComponents);
            if (!resized && ScreenshotClassifier.Classify(image).Content != ContentClass.PhotoLike) return;
            byte[] jpeg;
            try
            {
                jpeg = ImageCodec.EncodeJpeg(image, quality, null);
            }
            catch (CompressionException)
            {
                return;
            }
            if (!resized && jpeg.Length >= info.EncodedLength) return;
            var jpegComponents = outComponents == 1 || PixelScaler.IsExactGrey(image) ? 1 : 3;
            fixed (byte* j = jpeg) SmzNative.PdfReplaceWithJpeg(handle, index, j, (nuint)jpeg.Length, newWidth, newHeight, jpegComponents);
        }

        if (info.HasSmask != 0 && resized && Samples(index, true) is { } mask)
        {
            int mw = info.SmaskWidth, mh = info.SmaskHeight;
            if (mw <= 0 || mh <= 0 || mask.Length < mw * mh) return;
            var tw = Math.Max(1, (int)Math.Round(mw * scale, MidpointRounding.AwayFromZero));
            var th = Math.Max(1, (int)Math.Round(mh * scale, MidpointRounding.AwayFromZero));
            mask = PixelScaler.Scale(mask, mw, mh, 1, tw, th);
            fixed (byte* m = mask) SmzNative.PdfReplaceSmask(handle, index, m, (nuint)mask.Length, tw, th);
        }
    }

    byte[]? Samples(int index, bool smask)
    {
        byte* data = null;
        nuint length = 0;
        var status = smask ? SmzNative.PdfSmaskPixels(handle, index, &data, &length) : SmzNative.PdfImagePixels(handle, index, &data, &length);
        if (status != 0 || data == null) return null;
        try
        {
            return new ReadOnlySpan<byte>(data, checked((int)length)).ToArray();
        }
        finally
        {
            SmzNative.PdfFree(data);
        }
    }

}
