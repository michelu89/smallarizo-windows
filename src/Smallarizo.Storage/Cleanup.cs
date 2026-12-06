namespace Smallarizo.Storage;

public static class Cleanup
{
    public static readonly TimeSpan DefaultMaxAge = TimeSpan.FromHours(24);
    public const long DefaultSizeCap = 2_000_000_000;

    public static int RemoveResults(string? root = null, TimeSpan? maxAge = null, DateTime? now = null)
    {
        var age = maxAge ?? DefaultMaxAge;
        var moment = now ?? DateTime.UtcNow;
        var removed = 0;
        foreach (var entry in Entries(root ?? AppFolders.Results))
        {
            if (moment - Created(entry) > age && Delete(entry)) removed++;
        }
        return removed;
    }

    public static int EnforceSizeCap(string? root = null, long maxBytes = DefaultSizeCap)
    {
        var folders = Entries(root ?? AppFolders.Results).Select(e => (Path: e, Date: Created(e), Size: Size(e))).OrderBy(e => e.Date).ToList();
        var total = folders.Sum(f => f.Size);
        var removed = 0;
        foreach (var folder in folders)
        {
            if (total <= maxBytes) break;
            if (Delete(folder.Path))
            {
                total -= folder.Size;
                removed++;
            }
        }
        return removed;
    }

    public static int RemoveAllResults(string? root = null) => RemoveResults(root, TimeSpan.FromTicks(-1), DateTime.MaxValue);

    public static int RemoveWorkFiles(string? temp = null, TimeSpan? maxAge = null)
    {
        var folder = Path.Combine(temp ?? AppFolders.Temp, "work");
        return RemoveResults(folder, maxAge ?? TimeSpan.FromHours(1));
    }

    static IEnumerable<string> Entries(string root)
    {
        try
        {
            if (!Directory.Exists(root)) return [];
            return Directory.EnumerateFileSystemEntries(root)
                .Where(e => (File.GetAttributes(e) & FileAttributes.Hidden) == 0 && !Path.GetFileName(e).StartsWith('.'))
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    static DateTime Created(string path)
    {
        try
        {
            return Directory.Exists(path) ? Directory.GetCreationTimeUtc(path) : File.GetCreationTimeUtc(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return DateTime.UtcNow;
        }
    }

    internal static long Size(string path)
    {
        try
        {
            if (File.Exists(path)) return new FileInfo(path).Length;
            return new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    static bool Delete(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, true);
            else File.Delete(path);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
