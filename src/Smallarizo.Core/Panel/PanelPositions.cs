namespace Smallarizo.Core;

public static class PanelPositions
{
    public static readonly PanelPosition[] All = Enum.GetValues<PanelPosition>();

    public static readonly PanelPosition?[][] Grid =
    [
        [PanelPosition.TopLeft, PanelPosition.Top, PanelPosition.TopRight],
        [PanelPosition.Left, null, PanelPosition.Right],
        [PanelPosition.BottomLeft, PanelPosition.Bottom, PanelPosition.BottomRight],
    ];

    public static bool HugsLeft(this PanelPosition p) => p is PanelPosition.Left or PanelPosition.TopLeft or PanelPosition.BottomLeft;
    public static bool HugsRight(this PanelPosition p) => p is PanelPosition.Right or PanelPosition.TopRight or PanelPosition.BottomRight;
    public static bool HugsTop(this PanelPosition p) => p is PanelPosition.Top or PanelPosition.TopLeft or PanelPosition.TopRight;
    public static bool HugsBottom(this PanelPosition p) => p is PanelPosition.Bottom or PanelPosition.BottomLeft or PanelPosition.BottomRight;

    public static SlideEdge SlideEdge(this PanelPosition p)
    {
        if (p.HugsRight()) return Core.SlideEdge.Right;
        if (p.HugsLeft()) return Core.SlideEdge.Left;
        return p.HugsTop() ? Core.SlideEdge.Top : Core.SlideEdge.Bottom;
    }

    public static bool HandleIsVertical(this PanelPosition p) => p.HugsLeft() || p.HugsRight();

    public static string RawValue(this PanelPosition p) => p switch
    {
        PanelPosition.TopLeft => "topLeft",
        PanelPosition.Top => "top",
        PanelPosition.TopRight => "topRight",
        PanelPosition.Left => "left",
        PanelPosition.Right => "right",
        PanelPosition.BottomLeft => "bottomLeft",
        PanelPosition.Bottom => "bottom",
        _ => "bottomRight",
    };

    public static PanelPosition? Parse(string? raw) => All.Cast<PanelPosition?>().FirstOrDefault(p => p!.Value.RawValue() == raw);
}
