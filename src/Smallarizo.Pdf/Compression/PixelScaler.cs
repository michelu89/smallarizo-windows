using Smallarizo.Imaging;

namespace Smallarizo.Pdf;

internal static class PixelScaler
{
    public static byte[] Scale(byte[] pixels, int width, int height, int components, int newWidth, int newHeight)
    {
        var horizontal = Resample(pixels, width, height, components, newWidth, true);
        return Resample(horizontal, newWidth, height, components, newHeight, false);
    }

    static byte[] Resample(byte[] source, int width, int height, int components, int target, bool alongX)
    {
        var length = alongX ? width : height;
        var outWidth = alongX ? target : width;
        var outHeight = alongX ? height : target;
        var output = new byte[outWidth * outHeight * components];
        if (target == length)
        {
            Buffer.BlockCopy(source, 0, output, 0, output.Length);
            return output;
        }
        var ratio = (double)length / target;
        var starts = new int[target];
        var ends = new int[target];
        var weights = new List<double[]>(target);
        for (var t = 0; t < target; t++)
        {
            double from = t * ratio, to = Math.Min(length, (t + 1) * ratio);
            var first = (int)Math.Floor(from);
            var last = Math.Min(length - 1, (int)Math.Ceiling(to) - 1);
            if (ratio < 1)
            {
                var center = (t + 0.5) * ratio - 0.5;
                first = Math.Clamp((int)Math.Floor(center), 0, length - 1);
                last = Math.Min(length - 1, first + 1);
                var fraction = Math.Clamp(center - first, 0, 1);
                starts[t] = first;
                ends[t] = last;
                weights.Add(last == first ? [1] : [1 - fraction, fraction]);
                continue;
            }
            var w = new double[last - first + 1];
            for (var s = first; s <= last; s++) w[s - first] = Math.Min(to, s + 1) - Math.Max(from, s);
            var sum = w.Sum();
            for (var i = 0; i < w.Length; i++) w[i] /= sum;
            starts[t] = first;
            ends[t] = last;
            weights.Add(w);
        }
        var lines = alongX ? height : width;
        Parallel.For(0, lines, () => new double[components], (line, _, acc) =>
        {
            for (var t = 0; t < target; t++)
            {
                Array.Clear(acc);
                var w = weights[t];
                for (var s = starts[t]; s <= ends[t]; s++)
                {
                    var offset = alongX ? (line * width + s) * components : (s * width + line) * components;
                    var weight = w[s - starts[t]];
                    for (var c = 0; c < components; c++) acc[c] += source[offset + c] * weight;
                }
                var target0 = alongX ? (line * outWidth + t) * components : (t * outWidth + line) * components;
                for (var c = 0; c < components; c++) output[target0 + c] = (byte)Math.Clamp((int)Math.Round(acc[c]), 0, 255);
            }
            return acc;
        }, _ => { });
        return output;
    }

    public static bool IsGreyscale(byte[] rgb, int tolerance = 3)
    {
        for (var i = 0; i + 2 < rgb.Length; i += 3)
        {
            int r = rgb[i], g = rgb[i + 1], b = rgb[i + 2];
            if (Math.Abs(r - g) > tolerance || Math.Abs(g - b) > tolerance) return false;
        }
        return true;
    }

    public static byte[] ToGrey(byte[] rgb)
    {
        var grey = new byte[rgb.Length / 3];
        for (var i = 0; i < grey.Length; i++) grey[i] = (byte)((rgb[i * 3] * 299 + rgb[i * 3 + 1] * 587 + rgb[i * 3 + 2] * 114) / 1000);
        return grey;
    }

    public static RgbaImage ToImage(byte[] samples, int width, int height, int components)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            if (components == 1)
            {
                pixels[i * 4] = pixels[i * 4 + 1] = pixels[i * 4 + 2] = samples[i];
            }
            else
            {
                pixels[i * 4] = samples[i * 3];
                pixels[i * 4 + 1] = samples[i * 3 + 1];
                pixels[i * 4 + 2] = samples[i * 3 + 2];
            }
            pixels[i * 4 + 3] = 255;
        }
        return new RgbaImage(width, height, pixels);
    }

    public static bool IsExactGrey(RgbaImage image)
    {
        var p = image.Pixels;
        for (var i = 0; i < p.Length; i += 4)
        {
            if (p[i] != p[i + 1] || p[i + 1] != p[i + 2]) return false;
        }
        return true;
    }
}
