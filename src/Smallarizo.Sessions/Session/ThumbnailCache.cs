using Smallarizo.Core;

namespace Smallarizo.Sessions;

public sealed class ThumbnailCache<T>(Func<string, ImageKind, Task<T?>> load, int parallel = 2) where T : class
{
    readonly Lock gate = new();
    readonly Dictionary<Guid, T> images = [];
    readonly HashSet<Guid> loading = [];
    readonly HashSet<Guid> live = [];
    readonly SemaphoreSlim slots = new(parallel);

    public event Action? Loaded;

    public int Count
    {
        get
        {
            lock (gate) return images.Count;
        }
    }

    public T? Get(FileItem item)
    {
        lock (gate) return images.GetValueOrDefault(item.Lineage);
    }

    public void Put(FileItem item, T image)
    {
        lock (gate)
        {
            live.Add(item.Lineage);
            images[item.Lineage] = image;
        }
    }

    public void Request(IEnumerable<FileItem> items)
    {
        var wanted = new List<(Guid Lineage, Job Job)>();
        lock (gate)
        {
            foreach (var item in items)
            {
                live.Add(item.Lineage);
                if (item.Job is not { IsReadable: true } job || images.ContainsKey(item.Lineage) || !loading.Add(item.Lineage)) continue;
                wanted.Add((item.Lineage, job));
            }
        }
        foreach (var (lineage, job) in wanted) _ = Load(lineage, job.SourcePath, job.Kind);
    }

    public void Keep(IEnumerable<FileItem> items)
    {
        var lineages = items.Select(i => i.Lineage).ToHashSet();
        lock (gate)
        {
            live.Clear();
            live.UnionWith(lineages);
            foreach (var lineage in images.Keys.Where(l => !live.Contains(l)).ToList()) images.Remove(lineage);
        }
    }

    bool IsLive(Guid lineage)
    {
        lock (gate) return live.Contains(lineage);
    }

    async Task Load(Guid lineage, string path, ImageKind kind)
    {
        T? image;
        await slots.WaitAsync();
        try
        {
            image = IsLive(lineage) ? await load(path, kind) : null;
        }
        finally
        {
            slots.Release();
            lock (gate) loading.Remove(lineage);
        }
        lock (gate)
        {
            if (image == null || !live.Contains(lineage)) return;
            images[lineage] = image;
        }
        Loaded?.Invoke();
    }
}
