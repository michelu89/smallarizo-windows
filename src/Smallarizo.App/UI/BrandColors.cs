namespace Smallarizo.App;

public static class BrandColors
{
    public static readonly Windows.UI.Color Light = Windows.UI.Color.FromArgb(255, 0x4B, 0x4F, 0xE0);
    public static readonly Windows.UI.Color Dark = Windows.UI.Color.FromArgb(255, 0x8E, 0x91, 0xFF);

    public static uint Argb(bool dark)
    {
        var color = dark ? Dark : Light;
        return (uint)(color.A << 24 | color.R << 16 | color.G << 8 | color.B);
    }
}
