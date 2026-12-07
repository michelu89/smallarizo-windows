using System.Collections.Concurrent;

namespace Smallarizo.Core.Tests;

sealed class FakeEngine(IReadOnlySet<ImageKind>? kinds = null, TimeSpan? delay = null) : ICompressionEngine
{
    readonly IReadOnlySet<ImageKind> kinds = kinds ?? ImageKindExtensions.All.ToHashSet();
    readonly TimeSpan delay = delay ?? TimeSpan.FromMilliseconds(20);
    readonly object gate = new();
    int current;

    public int PeakConcurrency { get; private set; }

    public bool Supports(ImageKind kind) => kinds.Contains(kind);

    public async Task<CompressionOutput> CompressAsync(Job job, Action<double> progress, Action<int, int> pages, CancellationToken cancellation)
    {
        lock (gate)
        {
            current++;
            PeakConcurrency = Math.Max(PeakConcurrency, current);
        }
        try
        {
            progress(0.5);
            await Task.Delay(delay, cancellation);
            cancellation.ThrowIfCancellationRequested();
            return new CompressionOutput(new byte[Math.Max(1, job.OriginalBytes / 2)], job.Kind);
        }
        finally
        {
            lock (gate) current--;
        }
    }
}

sealed class MemoryStore(int? failAt = null) : IResultStoring
{
    readonly ConcurrentDictionary<string, byte[]> stored = new();
    int calls;

    public int Count => stored.Count;

    public string Store(byte[] data, string sourcePath, ImageKind kind)
    {
        if (Interlocked.Increment(ref calls) == failAt) throw new IOException("full");
        var path = $"/memory/{Guid.NewGuid()}/{Path.GetFileName(sourcePath)}";
        stored[path] = data;
        return path;
    }

    public bool Remove(string result) => stored.TryRemove(result, out _);
}

sealed class FakeProbe(int width = 100, int height = 50) : IMediaProbe
{
    public ProbeResult ProbeImage(string path, ImageKind kind) =>
        File.ReadAllBytes(path).Length > 16 ? new ProbeResult(true, width, height) : new ProbeResult(false, 0, 0);

    public bool IsReadablePdf(string path) => File.ReadAllText(path).Contains("%%EOF");
}

static class TempFolder
{
    public static string Make(string name)
    {
        var path = Path.Combine(Path.GetTempPath(), "SmallarizoTests", name + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(path);
        return path;
    }
}
