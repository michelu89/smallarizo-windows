using Microsoft.UI.Dispatching;
using Smallarizo.Core;

namespace Smallarizo.App;

public sealed class ScreenshotWatcher(AppState state, DispatcherQueue dispatcher)
{
    FileSystemWatcher? watcher;
    DispatcherQueueTimer? timer;
    readonly ScreenshotInbox inbox = new(IsComplete);
    int generation;
    bool ticking;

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
        UseFolder(folder);
        Start(folder);
        state.Notify();
    }

    void UseFolder(string folder) => state.Settings.Update(() =>
    {
        state.Settings.ScreenshotFolder = folder;
        state.Settings.AutoScreenshots = true;
    });

    public void EnableWithSuggested()
    {
        var folder = state.Settings.ScreenshotFolder ?? SuggestedFolder();
        UseFolder(folder);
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

    public void NoteOwnOutput(string path) => inbox.NoteOwnOutput(path, DateTimeOffset.Now);

    async void Start(string folder)
    {
        Stop();
        var current = generation;
        var now = DateTimeOffset.Now;
        var existing = await Task.Run(() => ExistingNames(folder));
        if (current != generation) return;
        if (existing == null)
        {
            Disable(L.T("The screenshot folder cannot be watched – automatic offering has been turned off."));
            return;
        }
        inbox.Start(existing, now);
        try
        {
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
        state.Notify();
    }

    static List<string>? ExistingNames(string folder)
    {
        try
        {
            return [.. Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName).OfType<string>()];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    void Stop()
    {
        generation++;
        if (watcher != null)
        {
            watcher.EnableRaisingEvents = false;
            watcher.Dispose();
            watcher = null;
        }
        timer?.Stop();
        timer = null;
    }

    void Consider(string path)
    {
        if (watcher == null) return;
        _ = Task.Run(() =>
        {
            try
            {
                inbox.Consider(path, File.GetCreationTime(path), DateTimeOffset.Now);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        });
    }

    async void Tick()
    {
        if (ticking || watcher is not { } current) return;
        ticking = true;
        try
        {
            var folder = current.Path;
            var now = DateTimeOffset.Now;
            var (exists, ready) = await Task.Run(() => Directory.Exists(folder) ? (true, inbox.Tick(now)) : (false, (IReadOnlyList<string>)[]));
            if (watcher != current) return;
            if (!exists) Disable(L.T("The screenshot folder was moved or deleted – automatic offering has been turned off."));
            else if (ready.Count > 0) state.HandleScreenshots(ready);
        }
        finally
        {
            ticking = false;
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
