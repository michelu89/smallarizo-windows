namespace Smallarizo.Core;

public enum CompressionError
{
    Unreadable,
    Unsupported,
    EncodingFailed,
    StorageFailed,
    DownloadFailed,
    PasswordRequired,
    WrongPassword,
    CodecMissing,
}
