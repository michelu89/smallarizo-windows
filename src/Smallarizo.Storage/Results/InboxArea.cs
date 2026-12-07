using Smallarizo.Core;

namespace Smallarizo.Storage;

public sealed class InboxArea(string? root = null)
{
    public string Root { get; } = root ?? TempAreas.Inbox;

    public int RemoveAll() => Cleanup.RemoveAllResults(Root);

    public string NewSlot()
    {
        var slot = Path.Combine(Root, Guid.NewGuid().ToString());
        Directory.CreateDirectory(slot);
        return slot;
    }

    public async Task<List<string>> ImportAll(IEnumerable<Func<Task<string?>>> imports)
    {
        var written = new List<string>();
        try
        {
            foreach (var import in imports)
            {
                if (await import().ConfigureAwait(false) is string path) written.Add(path);
            }
            return written;
        }
        catch
        {
            foreach (var path in written) Release(path);
            throw;
        }
    }

    public string? Import(string name, byte[] data)
    {
        var fileName = Path.GetFileName(name);
        foreach (var invalid in Path.GetInvalidFileNameChars()) fileName = fileName.Replace(invalid, '_');
        if (string.IsNullOrWhiteSpace(fileName) || ImageKindExtensions.FromPath(fileName) == null) return null;
        return Write(Path.Combine(NewSlot(), fileName), data);
    }

    public async Task<string> CopyInto(Func<string, Task<string>> copy)
    {
        var slot = NewSlot();
        try
        {
            return await copy(slot).ConfigureAwait(false);
        }
        catch
        {
            ReleaseSlot(slot);
            throw;
        }
    }

    string Write(string path, byte[] data)
    {
        try
        {
            File.WriteAllBytes(path, data);
            return path;
        }
        catch
        {
            ReleaseSlot(Path.GetDirectoryName(path)!);
            throw;
        }
    }

    void ReleaseSlot(string slot)
    {
        try
        {
            if (Directory.Exists(slot)) Directory.Delete(slot, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLog.Write("inbox slot not removed: " + exception.Message);
        }
    }

    public string? ImportImage(byte[] data, Func<string, string> name)
    {
        if (ImageKindExtensions.Sniff(data) is not ImageKind kind) return null;
        return Write(Path.Combine(NewSlot(), Path.GetFileName(name("." + kind.PreferredExtension()))), data);
    }

    public bool Release(string path)
    {
        var full = Path.GetFullPath(path);
        var rootPath = Path.GetFullPath(Root).TrimEnd(Path.DirectorySeparatorChar);
        if (!full.StartsWith(rootPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            if (File.Exists(full)) File.Delete(full);
            var folder = Path.GetDirectoryName(full);
            while (folder != null && folder.Length > rootPath.Length && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
                folder = Path.GetDirectoryName(folder);
            }
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
