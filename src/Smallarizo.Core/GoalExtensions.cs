namespace Smallarizo.Core;

public static class GoalExtensions
{
    public static readonly Goal[] All = Enum.GetValues<Goal>();
    public static readonly Goal[] Offered = [Goal.Auto, Goal.CustomSize, Goal.Smallest];

    public static int? TargetBytes(this Goal goal) => goal switch
    {
        Goal.Email5MB => 5_000_000,
        Goal.Portal2MB => 2_000_000,
        _ => null,
    };

    public static int? MaxLongEdge(this Goal goal) => goal switch
    {
        Goal.Messenger => 2560,
        Goal.Smallest => 2048,
        _ => null,
    };

    public static bool ConvertsToSrgb(this Goal goal) => goal != Goal.Auto;

    public static double MinimumSsim(this Goal goal) => goal == Goal.Smallest ? 0.95 : QualityGuard.DefaultThreshold;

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
