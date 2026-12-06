using System.Text.Json;

namespace Smallarizo.Storage;

public sealed class HistoryStore(string? filePath = null, TimeSpan? maxAge = null)
{
    readonly Lock gate = new();

    public static string DefaultPath => Path.Combine(AppFolders.Data, "History.json");

    public string FilePath { get; } = filePath ?? DefaultPath;
    public TimeSpan MaxAge { get; } = maxAge ?? Cleanup.DefaultMaxAge;

    public List<HistoryEntry> Entries(DateTimeOffset? now = null)
    {
        var moment = now ?? DateTimeOffset.Now;
        lock (gate)
        {
            var all = Load();
            var valid = all.Where(e => moment - e.Date <= MaxAge && File.Exists(e.OutputPath)).ToList();
            if (valid.Count != all.Count) Save(valid);
            return valid.OrderByDescending(e => e.Date).ToList();
        }
    }

    public void Add(IReadOnlyCollection<HistoryEntry> entries)
    {
        if (entries.Count == 0) return;
        var ids = entries.Select(e => e.Id).ToHashSet();
        lock (gate) Save([.. Load().Where(e => !ids.Contains(e.Id)), .. entries]);
    }

    public void RemoveAll()
    {
        lock (gate) Save([]);
    }

    List<HistoryEntry> Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return [];
            return JsonSerializer.Deserialize(File.ReadAllBytes(FilePath), StorageJson.Default.ListHistoryEntry) ?? [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    void Save(List<HistoryEntry> entries)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temporary = FilePath + ".tmp";
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(entries, StorageJson.Default.ListHistoryEntry));
            File.Move(temporary, FilePath, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLog.Write("history not saved: " + exception.Message);
        }
    }
}
