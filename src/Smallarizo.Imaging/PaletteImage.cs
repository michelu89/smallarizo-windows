using System.Runtime.InteropServices;

namespace Smallarizo.Imaging;

public sealed class PaletteImage(int width, int height, uint[] palette, byte[] indices, bool isExact)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public uint[] Palette { get; } = palette;
    public byte[] Indices { get; } = indices;
    public bool IsExact { get; } = isExact;

    public RgbaImage ToImage()
    {
        var pixels = new byte[Width * Height * 4];
        var output = MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
        for (var i = 0; i < Indices.Length; i++) output[i] = Palette[Indices[i]];
        return new RgbaImage(Width, Height, pixels);
    }
}
