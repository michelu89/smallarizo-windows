namespace Smallarizo.Core;

public static class GoalExtensions
{
    public static readonly Goal[] All = Enum.GetValues<Goal>();
    public static readonly Goal[] Offered = [Goal.Auto, Goal.CustomSize, Goal.Smallest];

    public static int? TargetBytes(this Goal goal) => goal == Goal.CustomSize ? null : (int?)GoalSpec.For(goal).TargetBytes;

    public static int? MaxLongEdge(this Goal goal) => GoalSpec.For(goal).MaxLongEdge;

    public static bool ConvertsToSrgb(this Goal goal) => GoalSpec.For(goal).ConvertsToSrgb;

    public static double MinimumSsim(this Goal goal) => GoalSpec.For(goal).MinimumSsim;

    public static string RawValue(this Goal goal) => goal switch
    {
        Goal.Auto => "auto",
        Goal.Messenger => "messenger",
        Goal.Email5MB => "email5MB",
        Goal.Portal2MB => "portal2MB",
        Goal.Smallest => "smallest",
        _ => "customSize",
    };

    public static Goal? Parse(string? raw)
    {
        foreach (var goal in All)
        {
            if (string.Equals(goal.RawValue(), raw, StringComparison.OrdinalIgnoreCase)) return goal;
        }
        return null;
    }
}
