namespace Smallarizo.Sessions.Tests;

public sealed partial class SessionTests
{
    Session NewSessionWithInbox(string inbox)
    {
        return Track(new Session(settings, new SessionServices
        {
            Results = new ResultStore(Path.Combine(folder, "results")),
            History = new HistoryStore(Path.Combine(folder, "history.json")),
            HasRoom = _ => true,
            SaveSuffix = () => "-small",
            EnforceSizeCap = _ => { },
            EnsureLocal = (_, _) => Task.CompletedTask,
            Engines = () => [engine],
            Intake = new FileIntake(new FakeProbe()),
            SaveNextToOriginal = (result, _, suffix) => CopyBeside(result, suffix),
            SaveToFolder = (result, _, target) =>
            {
                var path = Path.Combine(target, Path.GetFileName(result.OutputPath));
                File.Copy(result.OutputPath, path);
                return path;
            },
            IsTemporaryOriginal = path => TempAreas.IsTemporary(path, inbox),
        })
        { RemovalDelay = TimeSpan.Zero });
    }

    [Fact]
    public async Task PastedImageIsNotSavedIntoTheTempFolder()
    {
        settings.SaveMode = SaveMode.NextToOriginal;
        var inbox = Directory.CreateDirectory(Path.Combine(folder, "inbox")).FullName;
        var session = NewSessionWithInbox(inbox);
        var pasted = Path.Combine(inbox, "pasted.jpg");
        File.Move(FakeJpeg("pasted.jpg"), pasted);

        await RunUntilIdle(session, () => session.Start([pasted], Goal.Auto));
        await session.WhenSettled();

        Assert.Null(session.Items.Single().SavedPath);
        Assert.Single(Directory.GetFiles(inbox));
    }

    [Fact]
    public async Task PastedImageGoesToTheOutputFolderWhenOneIsSet()
    {
        settings.SaveMode = SaveMode.NextToOriginal;
        settings.OutputFolder = Directory.CreateDirectory(Path.Combine(folder, "out")).FullName;
        var inbox = Directory.CreateDirectory(Path.Combine(folder, "inbox")).FullName;
        var session = NewSessionWithInbox(inbox);
        var pasted = Path.Combine(inbox, "pasted.jpg");
        File.Move(FakeJpeg("pasted.jpg"), pasted);

        await RunUntilIdle(session, () => session.Start([pasted], Goal.Auto));
        await session.WhenSettled();

        Assert.StartsWith(settings.OutputFolder, session.Items.Single().SavedPath);
        Assert.Equal(SavePlace.Folder, session.Items.Single().Saved!.Place);
    }
}
