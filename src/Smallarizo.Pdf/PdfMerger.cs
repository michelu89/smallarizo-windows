using Smallarizo.Core;
using Smallarizo.Imaging;
using Smallarizo.Imaging.Native;

namespace Smallarizo.Pdf;

public static unsafe class PdfMerger
{
    public const double PageWidth = 595.28;
    const int MaxImageLongEdge = 4000;

    public static MergeResult Merge(IReadOnlyList<MergeSource> sources, string output, CancellationToken cancellation = default)
    {
        if (!SmzNative.IsAvailable) throw new CompressionException(CompressionError.CodecMissing);
        var notes = new HashSet<MergeNote>();
        var merge = SmzNative.MergeNew();
        if (merge == 0) throw new CompressionException(CompressionError.EncodingFailed);
        try
        {
            foreach (var source in sources)
            {
                cancellation.ThrowIfCancellationRequested();
                if (source.Kind == ImageKind.Pdf) AddPdf(merge, source, notes);
                else AddImage(merge, source, notes);
            }
            if (SmzNative.MergePageCount(merge) <= 0) throw new CompressionException(CompressionError.Unreadable);
            var folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(output));
            if (folder != null) Directory.CreateDirectory(folder);
            var error = stackalloc byte[512];
            if (SmzNative.MergeWrite(merge, output, error, 512) != 0) throw new CompressionException(CompressionError.EncodingFailed);
            return new MergeResult(output, SmzNative.MergePageCount(merge), notes);
        }
        finally
        {
            SmzNative.MergeFree(merge);
        }
    }

    static void AddPdf(nint merge, MergeSource source, HashSet<MergeNote> notes)
    {
        int needsPassword = 0, flags = 0;
        var error = stackalloc byte[512];
        var password = string.IsNullOrEmpty(source.Password) ? null : source.Password;
        var added = SmzNative.MergeAddPdf(merge, source.Path, password, &needsPassword, &flags, error, 512);
        if (added < 0)
        {
            if (needsPassword != 0) throw new CompressionException(password == null ? CompressionError.PasswordRequired : CompressionError.WrongPassword);
            throw new CompressionException(CompressionError.Unreadable);
        }
        if ((flags & 1) != 0) notes.Add(MergeNote.PasswordRemoved);
        if ((flags & 2) != 0) notes.Add(MergeNote.SignatureInvalidated);
        if ((flags & 4) != 0) notes.Add(MergeNote.BookmarksDropped);
    }

    static void AddImage(nint merge, MergeSource source, HashSet<MergeNote> notes)
    {
        SourceImage opened;
        RgbaImage image;
        try
        {
            opened = ImageCodec.Open(source.Path, source.Kind);
            image = ImageCodec.Decode(opened, Math.Min(opened.LongEdge, MaxImageLongEdge), true).Image;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new CompressionException(CompressionError.Unreadable);
        }
        if (opened.Frames > 1) notes.Add(MergeNote.AnimatedFirstFrameOnly);
        var flat = image.HasTransparency ? image.FlattenedOnWhite() : image;
        var jpeg = ImageCodec.EncodeJpeg(flat, 0.9, null);
        var components = PixelScaler.IsExactGrey(flat) ? 1 : 3;
        fixed (byte* data = jpeg)
        {
            if (SmzNative.MergeAddJpeg(merge, data, (nuint)jpeg.Length, flat.Width, flat.Height, components) < 0)
            {
                throw new CompressionException(CompressionError.EncodingFailed);
            }
        }
    }
}
