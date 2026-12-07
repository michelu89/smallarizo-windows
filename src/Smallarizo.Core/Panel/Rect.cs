namespace Smallarizo.Core;

public readonly record struct Rect(double X, double Y, double Width, double Height)
{
    public double Left => X;
    public double Top => Y;
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double MidX => X + Width / 2;
    public double MidY => Y + Height / 2;

    public bool Contains(double px, double py) => px >= X && px < Right && py >= Y && py < Bottom;

    public Rect Integral()
    {
        var left = Math.Floor(X);
        var top = Math.Floor(Y);
        return new Rect(left, top, Math.Ceiling(Right) - left, Math.Ceiling(Bottom) - top);
    }

    public Rect Inflate(double dx, double dy) => new(X - dx, Y - dy, Width + 2 * dx, Height + 2 * dy);
}
