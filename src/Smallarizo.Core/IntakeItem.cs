namespace Smallarizo.Core;

public sealed record IntakeItem(string Path, ImageKind Kind, long ByteCount, long PixelCount, bool IsReadable = true, bool NeedsDownload = false);
