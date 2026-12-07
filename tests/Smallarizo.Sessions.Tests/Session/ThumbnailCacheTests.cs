namespace Smallarizo.Sessions.Tests;

public sealed class ThumbnailCacheTests
{
    static FileItem Item(Guid lineage, string path = "a.jpg") =>
        new(Guid.NewGuid(), path, Goal.Auto) { Lineage = lineage, Job = new Job { SourcePath = path, Kind = ImageKind.Jpeg, OriginalBytes = 1, PixelCount = 1, Goal = Goal.Auto } };

    [Fact]
    public async Task ARerunKeepsItsPictureWithoutLoadingAgain()
    {
        var loads = 0;
        var cache = new ThumbnailCache<string>((path, _) =>
        {
            Interlocked.Increment(ref loads);
            return Task.FromResult<string?>(path);
        });
        var lineage = Guid.NewGuid();
        var first = Item(lineage);
        cache.Request([first]);
        await WaitFor(() => cache.Count == 1);

        var rerun = Item(lineage);
        cache.Request([rerun]);
        cache.Keep([rerun]);

        Assert.Equal("a.jpg", cache.Get(rerun));
        Assert.Equal("a.jpg", cache.Get(first));
        Assert.Equal(1, loads);
    }

    [Fact]
    public async Task OnlyTwoPicturesLoadAtOnce()
    {
        var running = 0;
        var peak = 0;
        var cache = new ThumbnailCache<string>(async (path, _) =>
        {
            var now = Interlocked.Increment(ref running);
            InterlockedMax(ref peak, now);
            await Task.Delay(30);
            Interlocked.Decrement(ref running);
            return path;
        });

        cache.Request(Enumerable.Range(0, 8).Select(i => Item(Guid.NewGuid(), $"{i}.jpg")).ToList());
        await WaitFor(() => cache.Count == 8);

        Assert.InRange(peak, 1, 2);
    }

    [Fact]
    public async Task ForgottenItemsDropTheirPictures()
    {
        var cache = new ThumbnailCache<string>((path, _) => Task.FromResult<string?>(path));
        var kept = Item(Guid.NewGuid(), "kept.jpg");
        var gone = Item(Guid.NewGuid(), "gone.jpg");
        cache.Request([kept, gone]);
        await WaitFor(() => cache.Count == 2);

        cache.Keep([kept]);

        Assert.Null(cache.Get(gone));
        Assert.Equal("kept.jpg", cache.Get(kept));
    }

    static void InterlockedMax(ref int target, int value)
    {
        int current;
        do current = Volatile.Read(ref target);
        while (value > current && Interlocked.CompareExchange(ref target, value, current) != current);
    }

    static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(20);
        Assert.True(condition());
    }
}
