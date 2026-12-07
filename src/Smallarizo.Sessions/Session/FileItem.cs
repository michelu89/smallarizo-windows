using Smallarizo.Core;

namespace Smallarizo.Sessions;

public sealed class FileItem(Guid id, string sourcePath, Goal goal)
{
    public Guid Id { get; } = id;
    public string SourcePath { get; } = sourcePath;
    public Goal Goal { get; } = goal;
    public JobState State { get; set; } = JobState.Queued;
    public (int Current, int Total)? Pages { get; set; }
    public SavedCopy? Saved { get; set; }
    public string? SavedPath => Saved?.Path;
    public Job? Job { get; init; }
    public Guid Lineage { get; init; } = id;
    public Guid Batch { get; init; }
    public long? Target { get; init; }

    public string Name => Path.GetFileName(SourcePath);

    public bool HasTemporaryOriginal => TempAreas.IsTemporary(SourcePath);

    public JobResult? Result => State.Status == JobStatus.Finished ? State.Result : null;

    public bool NeedsPassword => State.Status == JobStatus.Failed && State.Error is CompressionError.PasswordRequired or CompressionError.WrongPassword;

    public IEnumerable<string> OwnedFiles => Result is JobResult result
        ? new[] { result.OutputPath, result.Alternative?.OutputPath }.OfType<string>()
        : [];

    public FileItem Copy() => new(Id, SourcePath, Goal) { State = State, Pages = Pages, Saved = Saved, Job = Job, Target = Target, Lineage = Lineage, Batch = Batch };
}
