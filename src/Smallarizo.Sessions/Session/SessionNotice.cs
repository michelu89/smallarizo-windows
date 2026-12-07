using Smallarizo.Core;

namespace Smallarizo.Sessions;

public enum SessionNoticeKind
{
    NotEnoughDiskSpace,
    Unsupported,
    NoOutputFolder,
    SaveDamaged,
    SaveFailed,
    MergeFailed,
}

public sealed record SessionNotice(SessionNoticeKind Kind, string? FileName = null, IReadOnlyList<string>? FileNames = null, CompressionError? Error = null);
