using System.Numerics;

namespace Smallarizo.Core;

public static class QualityGuard
{
    public const double DefaultThreshold = 0.985;
    public const int AnalysisMaxSide = 1024;

    public static (int Width, int Height) AnalysisSize(int width, int height, int maxSide = AnalysisMaxSide)
    {
        var longEdge = Math.Max(width, height);
        if (longEdge <= maxSide) return (Math.Max(width, 1), Math.Max(height, 1));
        var scale = (double)maxSide / longEdge;
        return (Math.Max(1, (int)Math.Round(width * scale, MidpointRounding.AwayFromZero)),
            Math.Max(1, (int)Math.Round(height * scale, MidpointRounding.AwayFromZero)));
    }

    public static LumaPlane Luma(ReadOnlySpan<byte> rgba, int width, int height, int stride, int targetWidth, int targetHeight)
    {
        var count = targetWidth * targetHeight;
        var sums = new float[count];
        var weights = new int[count];
        var columnMap = new int[width];
        for (var x = 0; x < width; x++) columnMap[x] = (int)((long)x * targetWidth / width);
        for (var y = 0; y < height; y++)
        {
            var row = rgba.Slice(y * stride, width * 4);
            var targetRow = (int)((long)y * targetHeight / height) * targetWidth;
            for (var x = 0; x < width; x++)
            {
                var luma = PixelLuma(row.Slice(x * 4, 4));
                var index = targetRow + columnMap[x];
                sums[index] += luma;
                weights[index]++;
            }
        }
        for (var i = 0; i < count; i++)
        {
            if (weights[i] > 0)
            {
                sums[i] = sums[i] / weights[i] / 255f;
                continue;
            }
            var sx = Math.Min(width - 1, (int)((i % targetWidth + 0.5) * width / targetWidth));
            var sy = Math.Min(height - 1, (int)((i / targetWidth + 0.5) * height / targetHeight));
            sums[i] = PixelLuma(rgba.Slice(sy * stride + sx * 4, 4)) / 255f;
        }
        return new LumaPlane(targetWidth, targetHeight, sums);
    }

    static int PixelLuma(ReadOnlySpan<byte> pixel)
    {
        int a = pixel[3];
        int r = (pixel[0] * a + 255 * (255 - a) + 127) / 255;
        int g = (pixel[1] * a + 255 * (255 - a) + 127) / 255;
        int b = (pixel[2] * a + 255 * (255 - a) + 127) / 255;
        return (r * 1225 + g * 2404 + b * 467 + 2048) >> 12;
    }

    public static LumaPlane Reference(ReadOnlySpan<byte> rgba, int width, int height, int stride)
    {
        var size = AnalysisSize(width, height);
        return Luma(rgba, width, height, stride, size.Width, size.Height);
    }

    public static double Ssim(LumaPlane reference, ReadOnlySpan<byte> rgba, int width, int height, int stride) =>
        Ssim(reference, Luma(rgba, width, height, stride, reference.Width, reference.Height));

    public static double Ssim(LumaPlane x, LumaPlane y)
    {
        if (x.Width != y.Width || x.Height != y.Height) throw new ArgumentException("planes must have equal size");
        var count = x.Width * x.Height;
        if (count == 0) return 1;
        const float c1 = 0.01f * 0.01f;
        const float c2 = 0.03f * 0.03f;

        var xx = Multiply(x.Values, x.Values);
        var yy = Multiply(y.Values, y.Values);
        var xy = Multiply(x.Values, y.Values);
        var muX = Blur(x.Values, x.Width, x.Height);
        var muY = Blur(y.Values, x.Width, x.Height);
        var sXX = Blur(xx, x.Width, x.Height);
        var sYY = Blur(yy, x.Width, x.Height);
        var sXY = Blur(xy, x.Width, x.Height);

        double sum = 0;
        for (var i = 0; i < count; i++)
        {
            float mx = muX[i], my = muY[i];
            float mx2 = mx * mx, my2 = my * my, mxy = mx * my;
            var varX = sXX[i] - mx2;
            var varY = sYY[i] - my2;
            var cov = sXY[i] - mxy;
            var numerator = (2 * mxy + c1) * (2 * cov + c2);
            var denominator = (mx2 + my2 + c1) * (varX + varY + c2);
            sum += numerator / denominator;
        }
        return sum / count;
    }

    static float[] Multiply(float[] a, float[] b)
    {
        var output = new float[a.Length];
        var i = 0;
        var width = Vector<float>.Count;
        for (; i <= a.Length - width; i += width)
        {
            (new Vector<float>(a, i) * new Vector<float>(b, i)).CopyTo(output, i);
        }
        for (; i < a.Length; i++) output[i] = a[i] * b[i];
        return output;
    }

    static readonly float[] Kernel = MakeKernel();

    static float[] MakeKernel()
    {
        const float sigma = 1.5f;
        const int radius = 5;
        var kernel = new float[radius * 2 + 1];
        float total = 0;
        for (var i = -radius; i <= radius; i++)
        {
            kernel[i + radius] = MathF.Exp(-(i * i) / (2 * sigma * sigma));
            total += kernel[i + radius];
        }
        for (var i = 0; i < kernel.Length; i++) kernel[i] /= total;
        return kernel;
    }

    static float[] Blur(float[] input, int width, int height)
    {
        var temp = new float[input.Length];
        var output = new float[input.Length];
        const int radius = 5;
        var lanes = Vector<float>.Count;
        for (var y = 0; y < height; y++)
        {
            var row = y * width;
            var x = 0;
            for (; x < Math.Min(radius, width); x++) temp[row + x] = HorizontalScalar(input, row, x, width);
            for (; x + lanes + radius <= width; x += lanes)
            {
                var acc = Vector<float>.Zero;
                for (var k = 0; k < Kernel.Length; k++)
                {
                    acc += new Vector<float>(input, row + x + k - radius) * Kernel[k];
                }
                acc.CopyTo(temp, row + x);
            }
            for (; x < width; x++) temp[row + x] = HorizontalScalar(input, row, x, width);
        }
        for (var y = 0; y < height; y++)
        {
            var x = 0;
            for (; x + lanes <= width; x += lanes)
            {
                var acc = Vector<float>.Zero;
                for (var k = 0; k < Kernel.Length; k++)
                {
                    var sy = Math.Clamp(y + k - radius, 0, height - 1);
                    acc += new Vector<float>(temp, sy * width + x) * Kernel[k];
                }
                acc.CopyTo(output, y * width + x);
            }
            for (; x < width; x++)
            {
                float acc = 0;
                for (var k = 0; k < Kernel.Length; k++)
                {
                    var sy = Math.Clamp(y + k - radius, 0, height - 1);
                    acc += temp[sy * width + x] * Kernel[k];
                }
                output[y * width + x] = acc;
            }
        }
        return output;
    }

    static float HorizontalScalar(float[] input, int row, int x, int width)
    {
        float acc = 0;
        for (var k = 0; k < Kernel.Length; k++)
        {
            var sx = Math.Clamp(x + k - 5, 0, width - 1);
            acc += input[row + sx] * Kernel[k];
        }
        return acc;
    }

    public static async Task<(double Quality, T Payload, double Score)?> LowestPassingQuality<T>(
        double lower, double upper, int iterations, double threshold, Func<double, Task<(T Payload, double Score)>> evaluate,
        CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var top = await evaluate(upper).ConfigureAwait(false);
        if (top.Score < threshold) return null;
        (double Quality, T Payload, double Score) best = (upper, top.Payload, top.Score);
        var low = lower;
        var high = upper;
        for (var i = 0; i < iterations; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var mid = Math.Round((low + high) / 2 * 1000, MidpointRounding.AwayFromZero) / 1000;
            var candidate = await evaluate(mid).ConfigureAwait(false);
            if (candidate.Score >= threshold)
            {
                best = (mid, candidate.Payload, candidate.Score);
                high = mid;
            }
            else
            {
                low = mid;
            }
        }
        return best;
    }
}
