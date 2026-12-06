namespace Smallarizo.Core;

public static class ScreenshotWatchPolicy
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(30);

    public readonly record struct Candidate(string Path, DateTimeOffset Created, bool IsImage, bool IsScreenshot);

    public static bool ShouldOffer(Candidate candidate, DateTimeOffset watchStarted, DateTimeOffset now, IReadOnlySet<string> known, IReadOnlySet<string> ownOutputs)
    {
        var name = System.IO.Path.GetFileName(candidate.Path);
        if (!candidate.IsImage || !candidate.IsScreenshot) return false;
        if (name.StartsWith('.') || known.Contains(name) || ownOutputs.Contains(name)) return false;
        var stem = System.IO.Path.GetFileNameWithoutExtension(name);
        if (stem.EndsWith("-klein", StringComparison.Ordinal) || stem.EndsWith("-small", StringComparison.Ordinal)) return false;
        if (candidate.Created < watchStarted.AddSeconds(-1)) return false;
        return now - candidate.Created <= MaxAge;
    }
}
