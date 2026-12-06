namespace Smallarizo.Core;

public static class QualityLevels
{
    public const double InvisibleThreshold = 0.985;
    public const double SlightThreshold = 0.95;

    public static QualityLevel FromSsim(double ssim)
    {
        if (ssim >= InvisibleThreshold) return QualityLevel.NoVisibleDifference;
        if (ssim >= SlightThreshold) return QualityLevel.SlightlyVisible;
        return QualityLevel.ClearlyVisible;
    }

    public static bool SacrificesQuality(this QualityLevel level) =>
        level is QualityLevel.SlightlyVisible or QualityLevel.ClearlyVisible;
}
