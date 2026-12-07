namespace Smallarizo.Core;

public static class PanelPhases
{
    public static bool IsVisible(this PanelPhase phase) => phase != PanelPhase.Hidden;
}
