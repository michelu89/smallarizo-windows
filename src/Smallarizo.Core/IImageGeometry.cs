namespace Smallarizo.Core;

public interface IImageGeometry
{
    int? LongEdge(string path);

    int? LongEdge(byte[] data);
}
