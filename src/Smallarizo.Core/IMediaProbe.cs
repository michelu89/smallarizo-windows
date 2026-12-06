namespace Smallarizo.Core;

public interface IMediaProbe
{
    ProbeResult ProbeImage(string path, ImageKind kind);

    bool IsReadablePdf(string path);
}
