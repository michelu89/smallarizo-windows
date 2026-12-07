using Smallarizo.Core;
using Smallarizo.Pdf;

namespace Smallarizo.App;

public static class Texts
{
    public static string Title(this Goal goal) => goal switch
    {
        Goal.Auto => L.T("Automatic"),
        Goal.Messenger => L.T("For sending"),
        Goal.Email5MB => L.T("Email (under 5 MB)"),
        Goal.Portal2MB => L.T("Portal < 2 MB"),
        Goal.Smallest => L.T("Tiny"),
        _ => L.T("Fit to size"),
    };

    public static string Subtitle(this Goal goal, long targetBytes) => goal switch
    {
        Goal.Auto => L.T("Looks like the original"),
        Goal.Messenger => L.T("At most 2560 px, JPEG"),
        Goal.Email5MB => L.T("Under 5 MB in total"),
        Goal.Portal2MB => L.T("For upload forms"),
        Goal.Smallest => L.T("Much smaller, visibly softer"),
        _ => L.T("As good as possible up to {0}", Formatting.Bytes(targetBytes)),
    };

    public static string Glyph(this Goal goal) => goal switch
    {
        Goal.Auto => "",
        Goal.Messenger => "",
        Goal.Email5MB => "",
        Goal.Portal2MB => "",
        Goal.Smallest => "",
        _ => "",
    };

    public static string Title(this QualityLevel level) => level switch
    {
        QualityLevel.Lossless => L.T("Lossless"),
        QualityLevel.NoVisibleDifference => L.T("No visible difference"),
        QualityLevel.SlightlyVisible => L.T("Slightly visible"),
        _ => L.T("Clearly visible"),
    };

    public static Windows.UI.Color Color(this QualityLevel level) => level switch
    {
        QualityLevel.Lossless or QualityLevel.NoVisibleDifference => Windows.UI.Color.FromArgb(255, 0x34, 0xC7, 0x59),
        QualityLevel.SlightlyVisible => Windows.UI.Color.FromArgb(255, 0xFF, 0xCC, 0x00),
        _ => Windows.UI.Color.FromArgb(255, 0xFF, 0x95, 0x00),
    };

    public static string Text(this ResultDescription description) => description.Kind switch
    {
        ResultDescriptionKind.AlreadyOptimal => L.T("Already optimal"),
        ResultDescriptionKind.AnimatedUnchanged => L.T("Animated – left unchanged"),
        ResultDescriptionKind.SignedPdfUnchanged => L.T("Signed PDF – left unchanged"),
        ResultDescriptionKind.MultiPageUnchanged => L.T("Multi-page TIFF – left unchanged"),
        ResultDescriptionKind.VectorCleaned => L.T("SVG cleaned up – stays perfectly sharp"),
        ResultDescriptionKind.FitsTarget => L.T("Now fits in {0}", Formatting.Bytes(description.Bytes)),
        ResultDescriptionKind.AlreadyUnderTarget => L.T("Was already under {0} – only optimised slightly", Formatting.Bytes(description.Bytes)),
        ResultDescriptionKind.TargetMissed => L.T("{0} not reachable – as small as possible", Formatting.Bytes(description.Bytes)),
        _ => (description.Format, description.LongEdge) switch
        {
            (ImageKind format, int edge) => L.T("Saved as {0}, scaled to {1} px", format.DisplayName(), edge),
            (ImageKind format, null) => L.T("Saved as {0}", format.DisplayName()),
            (null, int edge) => L.T("Scaled to {0} px", edge),
            _ => L.T("Smaller, no visible difference"),
        },
    };

    public static string Notice(SessionNotice notice) => notice.Kind switch
    {
        SessionNoticeKind.NotEnoughDiskSpace => L.T("Not enough free disk space for these files."),
        SessionNoticeKind.Unsupported => L.T("Not supported: {0}", Formatting.NameList(notice.FileNames ?? [])),
        SessionNoticeKind.NoOutputFolder => L.T("No destination folder chosen – the result is ready to drag out only."),
        SessionNoticeKind.SaveDamaged => L.T("The result for “{0}” was damaged and was not saved.", notice.FileName ?? ""),
        SessionNoticeKind.SaveFailed => L.T("The result for “{0}” could not be saved.", notice.FileName ?? ""),
        SessionNoticeKind.MergeFailed => notice.Error is CompressionError error ? error.Message() : L.T("The files could not be combined."),
        _ => throw new ArgumentOutOfRangeException(nameof(notice), notice.Kind, null),
    };

    public static string Message(this CompressionError error) => error switch
    {
        CompressionError.Unreadable => L.T("The file could not be read"),
        CompressionError.Unsupported => L.T("Format not supported"),
        CompressionError.EncodingFailed => L.T("Compression failed"),
        CompressionError.StorageFailed => L.T("The result could not be saved"),
        CompressionError.DownloadFailed => L.T("Download from OneDrive failed"),
        CompressionError.PasswordRequired => L.T("Password protected"),
        CompressionError.WrongPassword => L.T("Wrong password"),
        CompressionError.CodecMissing => L.T("HEIC needs the HEIF image extension from the Microsoft Store"),
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, null),
    };

    public static string Message(this MergeNote note) => note switch
    {
        MergeNote.PasswordRemoved => L.T("Note: the new PDF has no password."),
        MergeNote.SignatureInvalidated => L.T("Note: the digital signature is no longer valid."),
        MergeNote.AnimatedFirstFrameOnly => L.T("Note: only the first frame of animated images."),
        MergeNote.BookmarksDropped => L.T("Note: bookmarks of the original PDFs are not included."),
        _ => throw new ArgumentOutOfRangeException(nameof(note), note, null),
    };

    public static string Explanation(JobResult result) => (result.SourceKind, result.OutputKind) switch
    {
        (_, ImageKind.Webp) => L.T("Saved as WebP for websites"),
        (ImageKind.Gif, ImageKind.Png) => L.T("Still image, much smaller as PNG"),
        (ImageKind.Tiff, ImageKind.Png) or (ImageKind.Bmp, ImageKind.Png) => L.T("Converted losslessly, much smaller"),
        (_, ImageKind.Png) => L.T("PNG because the image has transparency or is a graphic"),
        (ImageKind.Heic, ImageKind.Jpeg) or (ImageKind.Webp, ImageKind.Jpeg) => L.T("JPEG so every mail app can open it"),
        (_, ImageKind.Jpeg) => L.T("Photo without transparency, so JPEG"),
        _ => L.T("Converted because it gets much smaller"),
    };

    public static string Title(this OutputPreference preference) => preference switch
    {
        OutputPreference.Automatic => L.T("Automatic (recommended)"),
        OutputPreference.KeepOriginal => L.T("Keep file format"),
        _ => L.T("Save as WebP for websites"),
    };

    public static string Caption(this OutputPreference preference) => preference switch
    {
        OutputPreference.Automatic => L.T("Picks the smallest suitable format. TIFF and BMP become PNG or JPEG."),
        OutputPreference.KeepOriginal => L.T("Every file keeps its format. Saves less."),
        _ => L.T("Smallest files for websites. Not every app opens WebP."),
    };

    public static (string, string)[] Examples(this OutputPreference preference) => preference switch
    {
        OutputPreference.Automatic => [(L.T("TIFF photo"), L.T("JPEG")), (L.T("PNG with transparency"), L.T("PNG")), (L.T("Animated GIF"), L.T("stays GIF"))],
        OutputPreference.KeepOriginal => [(L.T("TIFF photo"), L.T("TIFF")), (L.T("PNG with transparency"), L.T("PNG")), (L.T("Animated GIF"), L.T("stays GIF"))],
        _ => [(L.T("TIFF photo"), L.T("WebP (or JPEG if smaller)")), (L.T("PNG with transparency"), L.T("WebP")), (L.T("Animated GIF"), L.T("stays GIF"))],
    };

    public static string Title(this PanelPosition position) => position switch
    {
        PanelPosition.TopLeft => L.T("Top left"),
        PanelPosition.Top => L.T("Top"),
        PanelPosition.TopRight => L.T("Top right"),
        PanelPosition.Left => L.T("Left"),
        PanelPosition.Right => L.T("Right"),
        PanelPosition.BottomLeft => L.T("Bottom left"),
        PanelPosition.Bottom => L.T("Bottom"),
        _ => L.T("Bottom right"),
    };

    public static string Title(this Smallarizo.Shell.HotKeyChoice choice) => choice switch
    {
        Smallarizo.Shell.HotKeyChoice.Off => L.T("Off"),
        Smallarizo.Shell.HotKeyChoice.CtrlAltShiftK => L.T("Ctrl+Alt+Shift+K"),
        Smallarizo.Shell.HotKeyChoice.CtrlAltSpace => L.T("Ctrl+Alt+Space"),
        _ => L.T("Ctrl+Alt+S"),
    };

    public static string DragHint(IEnumerable<ImageKind> kinds, OutputPreference preference)
    {
        var (hint, kind) = DragHints.For(kinds, preference);
        return hint switch
        {
            ConversionHint.WillBeWebp => L.T("Will be saved as WebP"),
            ConversionHint.GifAsPng => L.T("GIF will be saved as PNG"),
            ConversionHint.PngOrJpeg => L.T("{0} will be saved as PNG or JPEG", kind!.Value.DisplayName()),
            _ => "",
        };
    }

    public static string SizeTitle(TargetSizeOption option) =>
        option.IsCustom ? Formatting.Bytes(option.Bytes) + " ✎" : Formatting.Bytes(option.Bytes);
}
