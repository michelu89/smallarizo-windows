namespace Smallarizo.Core;

public sealed record GoalSpec(Goal Goal, long? TargetBytes, int? MaxLongEdge, bool ConvertsToSrgb, double MinimumSsim, double PdfDpi, double PdfQuality)
{
    public bool HasTargetSize => TargetBytes != null || Goal == Goal.CustomSize;

    public static GoalSpec For(Goal goal, long? customTargetBytes = null) => goal switch
    {
        Goal.Auto => new(goal, null, null, false, QualityGuard.DefaultThreshold, 150, 0.75),
        Goal.Messenger => new(goal, null, 2560, true, QualityGuard.DefaultThreshold, 120, 0.7),
        Goal.Email5MB => new(goal, 5_000_000, null, true, QualityGuard.DefaultThreshold, 150, 0.75),
        Goal.Portal2MB => new(goal, 2_000_000, null, true, QualityGuard.DefaultThreshold, 150, 0.75),
        Goal.Smallest => new(goal, null, 2048, true, 0.95, 96, 0.55),
        _ => new(goal, customTargetBytes, null, true, QualityGuard.DefaultThreshold, 150, 0.75),
    };
}
