using System.Text.Json;

namespace Smallarizo.Storage;

public sealed class HistoryStore(string? filePath = null, TimeSpan? maxAge = null)
{
    readonly Lock gate = new();
    List<HistoryEntry>? cache;
    int version;
    int written;
    Task writing = Task.CompletedTask;

    public static string DefaultPath => Path.Combine(AppFolders.Data, "History.json");

    public string FilePath { get; } = filePath ?? DefaultPath;
    public TimeSpan MaxAge { get; } = maxAge ?? Cleanup.DefaultMaxAge;

    public List<HistoryEntry> Entries(DateTimeOffset? now = null)
    {
        var moment = now ?? DateTimeOffset.Now;
        List<HistoryEntry> all;
        lock (gate) all = [.. Cached()];
        var stale = all.Where(e => moment - e.Date > MaxAge || !File.Exists(e.OutputPath)).Select(e => e.Id).ToHashSet();
        if (stale.Count == 0) return all.OrderByDescending(e => e.Date).ToList();
        lock (gate)
        {
            var kept = Cached().Where(e => !stale.Contains(e.Id)).ToList();
            Replace(kept);
            return kept.OrderByDescending(e => e.Date).ToList();
        }
    }

    public void Add(IReadOnlyCollection<HistoryEntry> entries)
    {
        if (entries.Count == 0) return;
        var ids = entries.Select(e => e.Id).ToHashSet();
        lock (gate) Replace([.. Cached().Where(e => !ids.Contains(e.Id)), .. entries]);
    }

    public void RemoveAll()
    {
        lock (gate) Replace([]);
    }

    public void Flush()
    {
        Task pending;
        lock (gate) pending = writing;
        pending.Wait();
    }

    List<HistoryEntry> Cached() => cache ??= Load();

    void Replace(List<HistoryEntry> entries)
    {
        cache = entries;
        version++;
        writing = writing.ContinueWith(_ => Persist(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    void Persist()
    {
        List<HistoryEntry> snapshot;
        int current;
        lock (gate)
        {
            if (written == version || cache == null) return;
            snapshot = [.. cache];
            current = version;
        }
        Save(snapshot);
        lock (gate) written = Math.Max(written, current);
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
