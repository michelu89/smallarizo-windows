namespace Smallarizo.Core;

public interface ICodecCapabilities
{
    bool CanEncode(ImageKind kind);
}
