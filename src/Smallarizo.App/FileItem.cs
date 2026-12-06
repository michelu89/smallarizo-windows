using Microsoft.UI.Xaml.Media;
using Smallarizo.Core;

namespace Smallarizo.App;

public sealed class FileItem(Guid id, string sourcePath, Goal goal)
{
    public Guid Id { get; } = id;
    public string SourcePath { get; } = sourcePath;
    public Goal Goal { get; } = goal;
    public JobState State { get; set; } = JobState.Queued;
    public ImageSource? Thumbnail { get; set; }
    public (int Current, int Total)? Pages { get; set; }
    public string? SavedPath { get; set; }

    public string Name => Path.GetFileName(SourcePath);

    public JobResult? Result => State.Status == JobStatus.Finished ? State.Result : null;

    public bool NeedsPassword => State.Status == JobStatus.Failed && State.Error is CompressionError.PasswordRequired or CompressionError.WrongPassword;

    public FileItem Copy() => new(Id, SourcePath, Goal) { State = State, Thumbnail = Thumbnail, Pages = Pages, SavedPath = SavedPath };
}
