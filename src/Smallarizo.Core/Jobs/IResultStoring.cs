namespace Smallarizo.Core;

public interface IResultStoring
{
    string Store(byte[] data, string sourcePath, ImageKind kind);

    bool Remove(string result);
}
