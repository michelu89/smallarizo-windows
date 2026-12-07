namespace Smallarizo.Core;

public sealed record DropPlan(IReadOnlyList<Job> Jobs, Goal Goal, long? Target, IReadOnlyList<string> Duplicates, long NeededBytes);

public static class IntakePlanner
{
    public static string Key(string path) => Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant();

    public static DropPlan Plan(IntakeResult resolved, Goal goal, long? customTarget, long settingsTarget, OutputPreference preference,
        IEnumerable<string> busySources)
    {
        var busy = busySources.Select(Key).ToHashSet();
        var fresh = new List<IntakeItem>();
        var duplicates = new List<string>();
        foreach (var item in resolved.Items)
        {
            if (busy.Add(Key(item.Path))) fresh.Add(item);
            else duplicates.Add(item.Path);
        }
        if (goal != Goal.Auto && fresh.Count > 0 && fresh.All(i => i.Kind == ImageKind.Svg)) goal = Goal.Auto;
        var target = customTarget ?? settingsTarget;
        var jobs = Job.Batch(fresh, goal, target, preference);
        return new DropPlan(jobs, goal, GoalSpec.For(goal, target).TargetBytes, duplicates, fresh.Sum(i => i.ByteCount));
    }
}
