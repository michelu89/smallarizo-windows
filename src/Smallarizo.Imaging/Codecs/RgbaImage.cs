namespace Smallarizo.Imaging;

public sealed class RgbaImage
{
    public RgbaImage(int width, int height, byte[] pixels)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (pixels.Length < width * height * 4) throw new ArgumentException("pixel buffer too small", nameof(pixels));
        Width = width;
        Height = height;
        Pixels = pixels;
    }

    public int Width { get; }
    public int Height { get; }
    public byte[] Pixels { get; }
    public int Stride => Width * 4;
    public int LongEdge => Math.Max(Width, Height);

    public byte[] ToPremultipliedBgra()
    {
        var source = Pixels;
        var bgra = new byte[Width * Height * 4];
        for (var i = 0; i < bgra.Length; i += 4)
        {
            var a = source[i + 3];
            bgra[i] = (byte)(source[i + 2] * a / 255);
            bgra[i + 1] = (byte)(source[i + 1] * a / 255);
            bgra[i + 2] = (byte)(source[i] * a / 255);
            bgra[i + 3] = a;
        }
        return bgra;
    }

    public static RgbaImage Blank(int width, int height, byte r = 255, byte g = 255, byte b = 255, byte a = 255)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = r;
            pixels[i + 1] = g;
            pixels[i + 2] = b;
            pixels[i + 3] = a;
        }
        return new RgbaImage(width, height, pixels);
    }

    public bool HasTransparency
    {
        get
        {
            var span = Pixels.AsSpan(0, Width * Height * 4);
            for (var i = 3; i < span.Length; i += 4)
            {
                if (span[i] != 255) return true;
            }
            return false;
        }
    }

    public RgbaImage FlattenedOnWhite()
    {
        var output = new byte[Width * Height * 4];
        var source = Pixels;
        for (var i = 0; i < output.Length; i += 4)
        {
            int a = source[i + 3];
            if (a == 255)
            {
                output[i] = source[i];
                output[i + 1] = source[i + 1];
                output[i + 2] = source[i + 2];
            }
            else
            {
                var inverse = 255 - a;
                output[i] = (byte)((source[i] * a + 255 * inverse + 127) / 255);
                output[i + 1] = (byte)((source[i + 1] * a + 255 * inverse + 127) / 255);
                output[i + 2] = (byte)((source[i + 2] * a + 255 * inverse + 127) / 255);
            }
            output[i + 3] = 255;
        }
        return new RgbaImage(Width, Height, output);
    }

    public byte[] ToRgb()
    {
        var count = Width * Height;
        var output = new byte[count * 3];
        for (int i = 0, j = 0; i < count; i++, j += 3)
        {
            output[j] = Pixels[i * 4];
            output[j + 1] = Pixels[i * 4 + 1];
            output[j + 2] = Pixels[i * 4 + 2];
        }
        return output;
    }

    public RgbaImage Oriented(int orientation)
    {
        if (orientation is < 2 or > 8) return this;
        var swap = orientation >= 5;
        int w = Width, h = Height;
        int ow = swap ? h : w, oh = swap ? w : h;
        var source = Pixels;
        var output = new byte[ow * oh * 4];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                int tx, ty;
                switch (orientation)
                {
                    case 2: tx = w - 1 - x; ty = y; break;
                    case 3: tx = w - 1 - x; ty = h - 1 - y; break;
                    case 4: tx = x; ty = h - 1 - y; break;
                    case 5: tx = y; ty = x; break;
                    case 6: tx = h - 1 - y; ty = x; break;
                    case 7: tx = h - 1 - y; ty = w - 1 - x; break;
                    default: tx = y; ty = w - 1 - x; break;
                }
                Buffer.BlockCopy(source, (y * w + x) * 4, output, (ty * ow + tx) * 4, 4);
            }
        }
        return new RgbaImage(ow, oh, output);
    }

    public RgbaImage Transformed(int rotation, int mirror)
    {
        var image = (rotation & 3) switch
        {
            1 => Oriented(8),
            2 => Oriented(3),
            3 => Oriented(6),
            _ => this,
        };
        return mirror switch
        {
            0 => image.Oriented(4),
            1 => image.Oriented(2),
            _ => image,
        };
    }
}
