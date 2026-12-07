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
        var budgets = Budgets([.. items.Select(i => i.ByteCount)], GoalSpec.For(goal, customTargetBytes).TargetBytes);
        var jobs = new List<Job>(items.Count);
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var budget = budgets[index];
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

    public static List<Job> Rebatch(IReadOnlyList<Job> jobs, Goal goal, long? customTargetBytes = null)
    {
        var budgets = Budgets([.. jobs.Select(j => j.OriginalBytes)], GoalSpec.For(goal, customTargetBytes).TargetBytes);
        return [.. jobs.Select((job, index) => job with { Id = Guid.NewGuid(), Goal = goal, ByteBudget = budgets[index] })];
    }

    static long?[] Budgets(IReadOnlyList<long> sizes, long? target)
    {
        var budgets = new long?[sizes.Count];
        if (target is not long limit) return budgets;
        long total = 0;
        foreach (var size in sizes) total += Math.Max(size, 1);
        for (var index = 0; index < sizes.Count; index++)
        {
            var share = (double)Math.Max(sizes[index], 1) / total;
            budgets[index] = Math.Max(1, (long)Math.Floor(limit * share));
        }
        return budgets;
    }
}
