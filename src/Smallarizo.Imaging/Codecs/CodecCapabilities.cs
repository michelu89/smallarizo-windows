using Smallarizo.Core;

namespace Smallarizo.Imaging;

public sealed class CodecCapabilities : ICodecCapabilities
{
    public static readonly CodecCapabilities Instance = new();

    public static readonly FormatPolicy Formats = new(Instance);

    public bool CanEncode(ImageKind kind) => ImageCodec.CanEncode(kind);
}
