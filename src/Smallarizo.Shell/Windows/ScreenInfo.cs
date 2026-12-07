namespace Smallarizo.Shell;

public readonly record struct ScreenInfo(Smallarizo.Core.Rect Bounds, Smallarizo.Core.Rect WorkArea, double Scale, bool IsPrimary, nint Monitor);
