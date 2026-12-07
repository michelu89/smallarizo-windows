using Smallarizo.Core;
using Smallarizo.Imaging;
using Smallarizo.Imaging.Svg;
using Smallarizo.Pdf;
using Smallarizo.Storage;

namespace Smallarizo.Sessions;

public sealed record SessionServices
{
    public Func<IReadOnlyList<ICompressionEngine>> Engines { get; init; } = () => [new ImageEngine(), new PdfEngine(), new SvgEngine()];
    public SynchronizationContext? Context { get; init; }
    public ResultStore Results { get; init; } = new();
    public InboxArea Inbox { get; init; } = new();
    public HistoryStore History { get; init; } = new();
    public FileIntake Intake { get; init; } = new(new ImageProbe(PdfPreflight.IsReadable));
    public Func<long, bool> HasRoom { get; init; } = bytes => DiskSpace.HasRoom(bytes);
    public Func<Task<string?>> ChooseOutputFolder { get; init; } = () => Task.FromResult<string?>(null);
    public Func<string> SaveSuffix { get; init; } = () => OriginalWriter.CurrentSuffix;
    public Func<JobResult, string?, string, string> SaveNextToOriginal { get; init; } = (result, password, suffix) =>
        OriginalWriter.SaveNextToOriginal(result.OutputPath, result.SourcePath, result.OutputKind, password, suffix);
    public Func<JobResult, string?, string, string> SaveToFolder { get; init; } = (result, password, folder) =>
        OriginalWriter.SaveToFolder(result.OutputPath, folder, result.SourcePath, result.OutputKind, password);
    public Action<IReadOnlyList<string>> EnforceSizeCap { get; init; } = live =>
    {
        Cleanup.EnforceSizeCap(keep: live);
        Cleanup.EnforceSizeCap(TempAreas.Inbox, Cleanup.DefaultSizeCap / 4, live, TimeSpan.FromMinutes(10));
    };
    public Func<string, bool> IsTemporaryOriginal { get; init; } = path => TempAreas.IsTemporary(path);
    public IPassThrough PassThrough { get; init; } = OriginalPassThrough.Instance;
    public Func<IReadOnlyList<MergeSource>, string, CancellationToken, MergeResult> Merge { get; init; } = PdfMerger.Merge;
    public Func<Job, CancellationToken, Task> EnsureLocal { get; init; } = (job, token) => CloudFiles.EnsureLocalAsync(job.SourcePath, null, token);
}
