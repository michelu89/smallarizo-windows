namespace Smallarizo.Core;

public static class TargetSizes
{
    public static long Bytes(this TargetSizeChoice choice, double customMB) => choice switch
    {
        TargetSizeChoice.OneMB => 1_000_000,
        TargetSizeChoice.TwoMB => 2_000_000,
        TargetSizeChoice.FiveMB => 5_000_000,
        _ => Math.Max(50_000, (long)Math.Round(customMB * 1_000_000, MidpointRounding.ToEven)),
    };

    static readonly TargetSizeChoice[] Fixed = [TargetSizeChoice.OneMB, TargetSizeChoice.TwoMB, TargetSizeChoice.FiveMB];

    public static List<TargetSizeOption> OrderedOptions(double customMB)
    {
        var all = Fixed.Select(c => new TargetSizeOption(c, c.Bytes(customMB))).ToList();
        var custom = new TargetSizeOption(TargetSizeChoice.Custom, TargetSizeChoice.Custom.Bytes(customMB));
        if (!all.Any(o => o.Bytes == custom.Bytes)) all.Add(custom);
        return all.OrderBy(o => o.Bytes).ToList();
    }

    public static TargetSizeChoice DisplayedSelection(TargetSizeChoice choice, double customMB)
    {
        if (choice != TargetSizeChoice.Custom) return choice;
        var bytes = TargetSizeChoice.Custom.Bytes(customMB);
        foreach (var c in Fixed)
        {
            if (c.Bytes(customMB) == bytes) return c;
        }
        return TargetSizeChoice.Custom;
    }

    public static string RawValue(this TargetSizeChoice choice) => choice switch
    {
        TargetSizeChoice.OneMB => "oneMB",
        TargetSizeChoice.TwoMB => "twoMB",
        TargetSizeChoice.FiveMB => "fiveMB",
        _ => "custom",
    };

    public static TargetSizeChoice? Parse(string? raw) => raw switch
    {
        "oneMB" => TargetSizeChoice.OneMB,
        "twoMB" => TargetSizeChoice.TwoMB,
        "fiveMB" => TargetSizeChoice.FiveMB,
        "custom" => TargetSizeChoice.Custom,
        _ => null,
    };
}
