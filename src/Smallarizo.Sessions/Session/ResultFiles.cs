using Smallarizo.Storage;

namespace Smallarizo.Sessions;

public sealed class ResultFiles(ResultStore results, InboxArea inbox)
{
    readonly Lock gate = new();
    readonly CancellationTokenSource flushing = new();
    readonly HashSet<Task> releasing = [];

    public TimeSpan Delay { get; set; } = TimeSpan.FromSeconds(60);

    public void Release(FileItem item, bool keepChosen = false, bool dropSource = false)
    {
        var outputs = keepChosen ? AlternativeOf(item) : item.OwnedFiles.ToList();
        var sources = dropSource ? [item.SourcePath] : Array.Empty<string>();
        if (outputs.Count == 0 && sources.Length == 0) return;
        var delay = Delay;
        var token = flushing.Token;
        var task = Task.Run(async () =>
        {
            if (delay > TimeSpan.Zero && !token.IsCancellationRequested)
            {
                await Task.Delay(delay, token).ContinueWith(_ => { }, TaskScheduler.Default);
            }
            foreach (var path in outputs) results.Remove(path);
            foreach (var path in sources) inbox.Release(path);
        });
        lock (gate) releasing.Add(task);
        _ = task.ContinueWith(done =>
        {
            lock (gate) releasing.Remove(done);
        }, TaskScheduler.Default);
    }

    public Task Flush()
    {
        flushing.Cancel();
        lock (gate) return Task.WhenAll([.. releasing]);
    }

    public void Discard(IEnumerable<string> sources)
    {
        foreach (var path in sources) inbox.Release(path);
    }

    public static IReadOnlyList<string> Live(IEnumerable<FileItem> items) =>
        [.. items.SelectMany(i => i.OwnedFiles.Append(i.SourcePath))];

    static List<string> AlternativeOf(FileItem item) =>
        item.Result?.Alternative?.OutputPath is string alternative ? [alternative] : [];
}
