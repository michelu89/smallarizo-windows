namespace Smallarizo.Core;

public sealed class ScreenshotInbox(Func<string, bool> isComplete, TimeSpan? quietPeriod = null)
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(30);
    static readonly TimeSpan OwnOutputMemory = TimeSpan.FromMinutes(5);

    readonly Lock gate = new();
    readonly HashSet<string> known = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, DateTimeOffset> ownOutputs = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, DateTimeOffset> pending = new(StringComparer.OrdinalIgnoreCase);
    DateTimeOffset started;
    DateTimeOffset? lastAdded;

    public TimeSpan QuietPeriod { get; } = quietPeriod ?? TimeSpan.FromSeconds(1.5);

    public bool IsEmpty
    {
        get
        {
            lock (gate) return pending.Count == 0;
        }
    }

    public void Start(IEnumerable<string> existingNames, DateTimeOffset now)
    {
        lock (gate)
        {
            known.Clear();
            known.UnionWith(existingNames);
            pending.Clear();
            lastAdded = null;
            started = now;
        }
    }

    public void NoteOwnOutput(string path, DateTimeOffset now)
    {
        lock (gate) ownOutputs[Path.GetFileName(path)] = now;
    }

    public bool Consider(string path, DateTimeOffset created, DateTimeOffset now)
    {
        var name = Path.GetFileName(path);
        if (ImageKindExtensions.FromPath(path) is not (ImageKind.Png or ImageKind.Jpeg)) return false;
        if (name.StartsWith('.') || LooksLikeOwnOutput(name)) return false;
        lock (gate)
        {
            if (known.Contains(name) || ownOutputs.ContainsKey(name)) return false;
            if (created < started.AddSeconds(-1) || now - created > MaxAge) return false;
            known.Add(name);
            pending.TryAdd(path, now);
            lastAdded = now;
            return true;
        }
    }

    public static bool LooksLikeOwnOutput(string name)
    {
        var stem = Path.GetFileNameWithoutExtension(name);
        var space = stem.LastIndexOf(' ');
        if (space > 0 && stem[(space + 1)..] is { Length: > 0 } counter && counter.All(char.IsAsciiDigit)) stem = stem[..space];
        return Formatting.KnownSuffixes.Any(suffix => stem.EndsWith(suffix, StringComparison.Ordinal));
    }

    public IReadOnlyList<string> Tick(DateTimeOffset now)
    {
        List<KeyValuePair<string, DateTimeOffset>> candidates;
        lock (gate)
        {
            foreach (var name in ownOutputs.Where(o => now - o.Value > OwnOutputMemory).Select(o => o.Key).ToList()) ownOutputs.Remove(name);
            foreach (var path in pending.Keys.Where(p => ownOutputs.ContainsKey(Path.GetFileName(p))).ToList()) pending.Remove(path);
            if (lastAdded is not DateTimeOffset last || pending.Count == 0 || now - last < QuietPeriod) return [];
            candidates = [.. pending.OrderBy(p => p.Value)];
        }
        var complete = candidates.Where(c => isComplete(c.Key)).Select(c => c.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ready = new List<string>();
        lock (gate)
        {
            foreach (var (path, seen) in candidates)
            {
                if (!pending.ContainsKey(path)) continue;
                if (complete.Contains(path))
                {
                    ready.Add(path);
                    pending.Remove(path);
                }
                else if (now - seen > MaxAge)
                {
                    pending.Remove(path);
                }
            }
        }
        return ready;
    }
}
