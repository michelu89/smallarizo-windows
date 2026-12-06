using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Smallarizo.Imaging.Native;

internal static unsafe partial class SmzNative
{
    const string Library = "smznative";

    [LibraryImport(Library, EntryPoint = "smz_free")]
    public static partial void Free(void* pointer);

    [LibraryImport(Library, EntryPoint = "smz_decoded_release")]
    public static partial void Release(SmzDecoded* image);

    [LibraryImport(Library, EntryPoint = "smz_jpeg_encode")]
    public static partial int JpegEncode(byte* pixels, int width, int height, int stride, int layout, int quality, int subsampling,
        int progressive, byte* icc, nuint iccLength, byte** output, nuint* outputLength);

    [LibraryImport(Library, EntryPoint = "smz_webp_features")]
    public static partial int WebpFeatures(byte* data, nuint length, int* width, int* height, int* hasAlpha, int* animated);

    [LibraryImport(Library, EntryPoint = "smz_webp_decode")]
    public static partial int WebpDecode(byte* data, nuint length, SmzDecoded* image);

    [LibraryImport(Library, EntryPoint = "smz_webp_encode")]
    public static partial int WebpEncode(byte* rgba, int width, int height, int stride, float quality, int lossless, int method,
        byte** output, nuint* outputLength);

    [LibraryImport(Library, EntryPoint = "smz_avif_decode")]
    public static partial int AvifDecode(byte* data, nuint length, int pixelsWanted, SmzDecoded* image);

    [LibraryImport(Library, EntryPoint = "smz_jxl_decode")]
    public static partial int JxlDecode(byte* data, nuint length, int pixelsWanted, SmzDecoded* image);

    [LibraryImport(Library, EntryPoint = "smz_oxipng")]
    public static partial int Oxipng(byte* input, nuint inputLength, byte level, byte** output, nuint* outputLength);

    [LibraryImport(Library, EntryPoint = "smz_oxipng_release")]
    public static partial void OxipngRelease(byte* pointer, nuint length);

    [LibraryImport(Library, EntryPoint = "smz_pdf_open", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint PdfOpen(string path, string? password, int* needsPassword, byte* error, nuint errorLength);

    [LibraryImport(Library, EntryPoint = "smz_pdf_close")]
    public static partial void PdfClose(nint pdf);

    [LibraryImport(Library, EntryPoint = "smz_pdf_is_encrypted")]
    public static partial int PdfIsEncrypted(nint pdf);

    [LibraryImport(Library, EntryPoint = "smz_pdf_page_count")]
    public static partial int PdfPageCount(nint pdf);

    [LibraryImport(Library, EntryPoint = "smz_pdf_is_signed")]
    public static partial int PdfIsSigned(nint pdf);

    [LibraryImport(Library, EntryPoint = "smz_pdf_scan")]
    public static partial int PdfScan(nint pdf, delegate* unmanaged[Cdecl]<void*, int, int, void> callback, void* context);

    [LibraryImport(Library, EntryPoint = "smz_pdf_image_info_at")]
    public static partial int PdfImageInfo(nint pdf, int index, SmzPdfImageInfo* info);

    [LibraryImport(Library, EntryPoint = "smz_pdf_image_pixels")]
    public static partial int PdfImagePixels(nint pdf, int index, byte** data, nuint* length);

    [LibraryImport(Library, EntryPoint = "smz_pdf_smask_pixels")]
    public static partial int PdfSmaskPixels(nint pdf, int index, byte** data, nuint* length);

    [LibraryImport(Library, EntryPoint = "smz_pdf_replace_with_jpeg")]
    public static partial int PdfReplaceWithJpeg(nint pdf, int index, byte* jpeg, nuint length, int width, int height, int components);

    [LibraryImport(Library, EntryPoint = "smz_pdf_replace_with_raw")]
    public static partial int PdfReplaceWithRaw(nint pdf, int index, byte* samples, nuint length, int width, int height);

    [LibraryImport(Library, EntryPoint = "smz_pdf_replace_smask")]
    public static partial int PdfReplaceSmask(nint pdf, int index, byte* samples, nuint length, int width, int height);

    [LibraryImport(Library, EntryPoint = "smz_pdf_merge_duplicate_images")]
    public static partial int PdfMergeDuplicateImages(nint pdf);

    [LibraryImport(Library, EntryPoint = "smz_pdf_write", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int PdfWrite(nint pdf, string path, byte* error, nuint errorLength);

    [LibraryImport(Library, EntryPoint = "smz_pdf_free")]
    public static partial void PdfFree(void* pointer);

    [LibraryImport(Library, EntryPoint = "smz_pdf_merge_new")]
    public static partial nint MergeNew();

    [LibraryImport(Library, EntryPoint = "smz_pdf_merge_add_pdf", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int MergeAddPdf(nint merge, string path, string? password, int* needsPassword, int* flags, byte* error, nuint errorLength);

    [LibraryImport(Library, EntryPoint = "smz_pdf_merge_add_jpeg")]
    public static partial int MergeAddJpeg(nint merge, byte* jpeg, nuint length, int width, int height, int components);

    [LibraryImport(Library, EntryPoint = "smz_pdf_merge_page_count")]
    public static partial int MergePageCount(nint merge);

    [LibraryImport(Library, EntryPoint = "smz_pdf_merge_write", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int MergeWrite(nint merge, string path, byte* error, nuint errorLength);

    [LibraryImport(Library, EntryPoint = "smz_pdf_merge_free")]
    public static partial void MergeFree(nint merge);

    public static byte[] TakeBytes(byte* data, nuint length)
    {
        if (data == null) return [];
        var copy = new ReadOnlySpan<byte>(data, checked((int)length)).ToArray();
        Free(data);
        return copy;
    }

    static readonly Lazy<bool> available = new(Probe);

    public static bool IsAvailable => available.Value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    static bool Probe()
    {
        try
        {
            Free(null);
            return true;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }
}
