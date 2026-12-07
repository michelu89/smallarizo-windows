using System.Globalization;

namespace Smallarizo.Core;

public static class Formatting
{
    public static CultureInfo Culture { get; set; } = CultureInfo.GetCultureInfo("en-US");

    public static CultureInfo CultureFor(string? language) =>
        CultureInfo.GetCultureInfo(language?.StartsWith("de", StringComparison.OrdinalIgnoreCase) == true ? "de-DE" : "en-US");

    public static bool IsGerman(CultureInfo culture) => culture.TwoLetterISOLanguageName == "de";

    public static string Bytes(long count, CultureInfo? culture = null)
    {
        culture ??= Culture;
        var german = IsGerman(culture);
        if (count == 0) return german ? "Null KB" : "Zero KB";
        if (count < 1000) return string.Format(culture, german ? "{0} Byte" : (count == 1 ? "{0} byte" : "{0} bytes"), count);
        if (count < 999_500) return Math.Round(count / 1000.0, MidpointRounding.AwayFromZero).ToString("0", culture) + " KB";
        if (count < 999_950_000) return (count / 1_000_000.0).ToString("0.#", culture) + " MB";
        return (count / 1_000_000_000.0).ToString("0.##", culture) + " GB";
    }

    public static string ReductionLabel(double fraction, CultureInfo? culture = null)
    {
        culture ??= Culture;
        var percent = (int)Math.Round(fraction * 100, MidpointRounding.AwayFromZero);
        return IsGerman(culture) ? $"−{percent} %" : $"−{percent}%";
    }

    public static string Percent(double fraction, CultureInfo? culture = null)
    {
        culture ??= Culture;
        var percent = (int)Math.Round(fraction * 100, MidpointRounding.AwayFromZero);
        return IsGerman(culture) ? $"{percent} %" : $"{percent}%";
    }

    public static string NameList(IReadOnlyList<string> names, int limit = 3)
    {
        var shown = string.Join(", ", names.Take(limit));
        return names.Count > limit ? shown + " …" : shown;
    }

    public static string OutputSuffix(string? language) =>
        language?.StartsWith("de", StringComparison.OrdinalIgnoreCase) == true ? "-klein" : "-small";

    public static readonly string[] KnownSuffixes = ["-klein", "-small"];
}
