namespace Smallarizo.Core;

public sealed class BurstBatcher(TimeSpan? quietPeriod = null)
{
    readonly List<string> pending = [];
    DateTimeOffset? lastAdded;

    public TimeSpan QuietPeriod { get; } = quietPeriod ?? TimeSpan.FromSeconds(1.5);

    public bool IsEmpty => pending.Count == 0;

    public void Add(string path, DateTimeOffset date)
    {
        if (!pending.Contains(path, StringComparer.OrdinalIgnoreCase)) pending.Add(path);
        lastAdded = date;
    }

    public List<string>? FlushIfDue(DateTimeOffset now)
    {
        if (lastAdded is not DateTimeOffset last || pending.Count == 0 || now - last < QuietPeriod) return null;
        var batch = pending.ToList();
        pending.Clear();
        lastAdded = null;
        return batch;
    }
}
