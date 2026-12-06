using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Smallarizo.Core;
using Smallarizo.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Smallarizo.App;

public static class Thumbnails
{
    public static async Task<ImageSource?> Load(string path, ImageKind kind, int maxSide)
    {
        try
        {
            if (kind == ImageKind.Pdf) return await PdfPage(path, (uint)maxSide);
            var image = await Task.Run(() => Decode(path, kind, maxSide));
            return image == null ? null : ToBitmap(image);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return null;
        }
    }

    static RgbaImage? Decode(string path, ImageKind kind, int maxSide)
    {
        if (kind == ImageKind.Svg) return Imaging.Svg.SvgEngine.Render(File.ReadAllBytes(path), maxSide);
        var source = ImageCodec.Open(path, kind);
        return ImageCodec.Decode(source, maxSide, true).Image;
    }

    public static async Task<RgbaImage?> DecodeFull(string path, int? maxSide)
    {
        var kind = ImageKindExtensions.FromPath(path) ?? ImageKind.Png;
        return await Task.Run(() =>
        {
            try
            {
                return Decode(path, kind, maxSide ?? 8000);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                return null;
            }
        });
    }

    public static WriteableBitmap ToBitmap(RgbaImage image)
    {
        var bitmap = new WriteableBitmap(image.Width, image.Height);
        var source = image.Pixels;
        var bgra = new byte[source.Length];
        for (var i = 0; i < source.Length; i += 4)
        {
            var a = source[i + 3];
            bgra[i] = (byte)(source[i + 2] * a / 255);
            bgra[i + 1] = (byte)(source[i + 1] * a / 255);
            bgra[i + 2] = (byte)(source[i] * a / 255);
            bgra[i + 3] = a;
        }
        using (var stream = bitmap.PixelBuffer.AsStream())
        {
            stream.Write(bgra, 0, bgra.Length);
        }
        bitmap.Invalidate();
        return bitmap;
    }

    public static async Task<ImageSource?> PdfPage(string path, uint maxSide, uint index = 0)
    {
        var file = await StorageFile.GetFileFromPathAsync(path);
        var document = await Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(file);
        if (document.PageCount == 0) return null;
        using var page = document.GetPage(Math.Min(index, document.PageCount - 1));
        var size = page.Size;
        var scale = maxSide / Math.Max(size.Width, size.Height);
        var options = new Windows.Data.Pdf.PdfPageRenderOptions
        {
            DestinationWidth = (uint)Math.Max(1, size.Width * scale),
            DestinationHeight = (uint)Math.Max(1, size.Height * scale),
        };
        using var stream = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(stream, options);
        stream.Seek(0);
        var bitmap = new BitmapImage();
        await bitmap.SetSourceAsync(stream);
        return bitmap;
    }

    public static async Task<uint> PdfPageCount(string path)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            var document = await Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(file);
            return document.PageCount;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return 0;
        }
    }
}
