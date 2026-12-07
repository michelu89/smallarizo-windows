using Smallarizo.Core;

namespace Smallarizo.Storage;

public sealed class ResultStore(string? root = null) : IResultStoring
{
    public string Root { get; } = root ?? AppFolders.Results;

    public string Store(byte[] data, string sourcePath, ImageKind kind)
    {
        var folder = Path.Combine(Root, Guid.NewGuid().ToString());
        Directory.CreateDirectory(folder);
        var destination = Path.Combine(folder, FileName(sourcePath, kind));
        try
        {
            using var stream = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(data);
            stream.Flush(true);
        }
        catch
        {
            TryDelete(folder);
            throw;
        }
        return destination;
    }

    public static string FileName(string sourcePath, ImageKind kind)
    {
        var name = Path.GetFileNameWithoutExtension(sourcePath);
        var extension = Path.GetExtension(sourcePath);
        if (extension.Length > 1 && ImageKindExtensions.FromExtension(extension) == kind) return name + extension;
        return $"{name}.{kind.PreferredExtension()}";
    }

    public bool Remove(string result)
    {
        var folder = Path.GetFullPath(Path.GetDirectoryName(result) ?? "");
        var rootPath = Path.GetFullPath(Root).TrimEnd(Path.DirectorySeparatorChar);
        if (!folder.StartsWith(rootPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return false;
        return TryDelete(folder);
    }

    static bool TryDelete(string folder)
    {
        try
        {
            Directory.Delete(folder, true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
