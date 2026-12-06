namespace Smallarizo.Core;

public sealed class LumaPlane(int width, int height, float[] values)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public float[] Values { get; } = values;
}
