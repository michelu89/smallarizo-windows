namespace Smallarizo.Core;

public static class PanelPlacement
{
    public const double HandleLength = 64;
    public const double HandleThickness = 10;
    public const double CornerInset = 28;
    public const double CatchMargin = 6;
    public const double HiddenCatchThickness = 2;
    public const double HiddenCatchLength = 160;

    public static int? ScreenIndex(PanelScreenMode mode, double mouseX, double mouseY, IReadOnlyList<Rect> screens, int primaryIndex = 0)
    {
        if (screens.Count == 0) return null;
        if (mode != PanelScreenMode.FollowMouse) return primaryIndex;
        for (var i = 0; i < screens.Count; i++)
        {
            if (screens[i].Contains(mouseX, mouseY)) return i;
        }
        return primaryIndex;
    }

    public static Rect ContentFrame(double width, double height, PanelPosition position, Rect area)
    {
        width = Math.Min(width, area.Width);
        height = Math.Min(height, area.Height);
        double x = position.HugsLeft() ? area.Left : position.HugsRight() ? area.Right - width : area.MidX - width / 2;
        double y = position.HugsTop() ? area.Top : position.HugsBottom() ? area.Bottom - height : area.MidY - height / 2;
        return new Rect(x, y, width, height);
    }

    public static Rect HandleFrame(PanelPosition position, Rect area, double scale = 1, double? length = null, double? thickness = null)
    {
        var l = (length ?? HandleLength) * scale;
        var t = (thickness ?? HandleThickness) * scale;
        var inset = CornerInset * scale;
        double x, y, w, h;
        if (position.HandleIsVertical())
        {
            w = t;
            h = l;
            x = position.HugsLeft() ? area.Left : area.Right - t;
            y = position.HugsTop() ? area.Top + inset : position.HugsBottom() ? area.Bottom - inset - l : area.MidY - l / 2;
        }
        else
        {
            w = l;
            h = t;
            x = area.MidX - l / 2;
            y = position.HugsTop() ? area.Top : area.Bottom - t;
        }
        return new Rect(x, y, w, h).Integral();
    }

    public static Rect CatchFrame(PanelPosition position, Rect area, double scale, bool handleVisible)
    {
        if (!handleVisible)
        {
            return HandleFrame(position, area, scale, HiddenCatchLength, HiddenCatchThickness);
        }
        return HandleFrame(position, area, scale, HandleLength + 2 * CatchMargin, HandleThickness + CatchMargin);
    }

    public static Rect HiddenFrame(Rect shown, PanelPosition position, Rect area)
    {
        return position.SlideEdge() switch
        {
            SlideEdge.Right => shown with { X = area.Right },
            SlideEdge.Left => shown with { X = area.Left - shown.Width },
            SlideEdge.Top => shown with { Y = area.Top - shown.Height },
            _ => shown with { Y = area.Bottom },
        };
    }

    public static double EaseOutCubic(double t)
    {
        t = Math.Clamp(t, 0, 1);
        var u = 1 - t;
        return 1 - u * u * u;
    }
}
