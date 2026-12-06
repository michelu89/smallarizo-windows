using Smallarizo.Core;

namespace Smallarizo.Storage;

public sealed record HistoryEntry(Guid Id, DateTimeOffset Date, string SourceName, string OutputPath, long OriginalBytes, long OutputBytes,
    string PresetId)
{
    public static HistoryEntry From(JobResult result, Goal goal, DateTimeOffset? date = null) =>
        new(result.JobId, date ?? DateTimeOffset.Now, Path.GetFileName(result.SourcePath), result.OutputPath, result.OriginalBytes,
            result.OutputBytes, goal.RawValue());
}
