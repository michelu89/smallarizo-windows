using Microsoft.UI.Dispatching;
using Smallarizo.Core;

namespace Smallarizo.App;

public sealed class ScreenshotWatcher(AppState state, DispatcherQueue dispatcher)
{
    FileSystemWatcher? watcher;
    DispatcherQueueTimer? timer;
    HashSet<string> known = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> ownOutputs = new(StringComparer.OrdinalIgnoreCase);
    DateTimeOffset watchStarted = DateTimeOffset.Now;
    BurstBatcher batcher = new();

    public string? Folder => watcher?.Path ?? state.Settings.ScreenshotFolder;

    public bool IsWatching => watcher != null;

    public static string SuggestedFolder()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        var screenshots = Path.Combine(pictures, "Screenshots");
        return Directory.Exists(screenshots) ? screenshots : pictures;
    }

    public void ResumeIfEnabled()
    {
        if (!state.Settings.AutoScreenshots) return;
        var folder = state.Settings.ScreenshotFolder ?? SuggestedFolder();
        if (!Directory.Exists(folder))
        {
            Disable(L.T("The screenshot folder can no longer be reached – automatic offering has been turned off."));
            return;
        }
        Start(folder);
    }

    public async void Enable(nint owner)
    {
        var folder = await FilePickers.ChooseFolder(owner);
        if (folder == null)
        {
            if (!IsWatching) state.Settings.AutoScreenshots = false;
            state.Notify();
            return;
        }
        state.Settings.ScreenshotFolder = folder;
        state.Settings.AutoScreenshots = true;
        Start(folder);
        state.Notify();
    }

    public void EnableWithSuggested()
    {
        var folder = state.Settings.ScreenshotFolder ?? SuggestedFolder();
        state.Settings.ScreenshotFolder = folder;
        state.Settings.AutoScreenshots = true;
        Start(folder);
    }

    public void Disable(string? note)
    {
        Stop();
        state.Settings.AutoScreenshots = false;
        if (note != null) state.Notice = note;
        state.Notify();
        Log.Write("screenshot watching off");
    }

    public void NoteOwnOutput(string path) => ownOutputs.Add(Path.GetFileName(path));

    void Start(string folder)
    {
        Stop();
        watchStarted = DateTimeOffset.Now;
        try
        {
            known = Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            watcher = new FileSystemWatcher(folder) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName | NotifyFilters.CreationTime };
            watcher.Created += (_, e) => dispatcher.TryEnqueue(() => Consider(e.FullPath));
            watcher.Renamed += (_, e) => dispatcher.TryEnqueue(() => Consider(e.FullPath));
            watcher.Error += (_, _) => dispatcher.TryEnqueue(() => Disable(L.T("The screenshot folder cannot be watched – automatic offering has been turned off.")));
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Disable(L.T("The screenshot folder cannot be watched – automatic offering has been turned off."));
            return;
        }
        timer = dispatcher.Repeating(TimeSpan.FromMilliseconds(500), Tick);
        timer.Start();
        Log.Write("screenshot watching on");
    }

    void Stop()
    {
        if (watcher != null)
        {
            watcher.EnableRaisingEvents = false;
            watcher.Dispose();
            watcher = null;
        }
        timer?.Stop();
        timer = null;
        batcher = new BurstBatcher();
    }

    void Consider(string path)
    {
        if (watcher == null) return;
        DateTimeOffset created;
        try
        {
            created = File.GetCreationTime(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return;
        }
        var kind = ImageKindExtensions.FromPath(path);
        var candidate = new ScreenshotWatchPolicy.Candidate(path, created, kind is ImageKind.Png or ImageKind.Jpeg, true);
        if (!ScreenshotWatchPolicy.ShouldOffer(candidate, watchStarted, DateTimeOffset.Now, known, ownOutputs)) return;
        known.Add(Path.GetFileName(path));
        batcher.Add(path, DateTimeOffset.Now);
    }

    void Tick()
    {
        if (watcher != null && !Directory.Exists(watcher.Path))
        {
            Disable(L.T("The screenshot folder was moved or deleted – automatic offering has been turned off."));
            return;
        }
        if (batcher.FlushIfDue(DateTimeOffset.Now) is { Count: > 0 } batch)
        {
            var ready = batch.Where(IsComplete).ToList();
            if (ready.Count > 0) state.HandleScreenshots(ready);
        }
    }

    static bool IsComplete(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return stream.Length > 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
