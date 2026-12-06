namespace Smallarizo.Core;

public sealed record Job
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string SourcePath { get; init; }
    public required ImageKind Kind { get; init; }
    public required long OriginalBytes { get; init; }
    public required long PixelCount { get; init; }
    public required Goal Goal { get; init; }
    public long? ByteBudget { get; init; }
    public string? Password { get; init; }
    public bool NeedsDownload { get; init; }
    public bool IsReadable { get; init; } = true;
    public OutputPreference OutputPreference { get; init; } = OutputPreference.Automatic;

    public Job WithPassword(string password) => this with { Id = Guid.NewGuid(), Password = password };

    public Job WithPreference(OutputPreference preference) => this with { OutputPreference = preference };

    public static List<Job> Batch(
        IReadOnlyList<IntakeItem> items, Goal goal, long? customTargetBytes = null,
        OutputPreference preference = OutputPreference.Automatic)
    {
        long total = 0;
        foreach (var item in items) total += Math.Max(item.ByteCount, 1);
        long? batchTarget = goal == Goal.CustomSize ? customTargetBytes : goal.TargetBytes();
        var jobs = new List<Job>(items.Count);
        foreach (var item in items)
        {
            long? budget = null;
            if (batchTarget is long target && total > 0)
            {
                var share = (double)Math.Max(item.ByteCount, 1) / total;
                budget = Math.Max(1, (long)Math.Floor(target * share));
            }
            jobs.Add(new Job
            {
                SourcePath = item.Path,
                Kind = item.Kind,
                OriginalBytes = item.ByteCount,
                PixelCount = item.PixelCount,
                Goal = goal,
                ByteBudget = budget,
                NeedsDownload = item.NeedsDownload,
                IsReadable = item.IsReadable,
                OutputPreference = preference,
            });
        }
        return jobs;
    }
}
