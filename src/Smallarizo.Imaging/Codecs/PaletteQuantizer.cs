using System.Runtime.InteropServices;

namespace Smallarizo.Imaging;

public static class PaletteQuantizer
{
    public readonly record struct Options(int MaxColors = 256, bool Refine = true, bool Dither = true);

    const int BinCount = 1 << 18;

    public static PaletteImage Quantize(RgbaImage image, Options? options = null)
    {
        var settings = options ?? new Options(MaxColors: 256);
        var maxColors = Math.Clamp(settings.MaxColors, 2, 256);
        var pixels = MemoryMarshal.Cast<byte, uint>(image.Pixels.AsSpan(0, image.Width * image.Height * 4));
        var exact = ExactPalette(pixels, image.Width, image.Height, maxColors);
        if (exact != null) return exact;
        var palette = MedianCut(pixels, maxColors);
        if (settings.Refine) palette = KMeans(pixels, palette, 3);
        var indices = Map(pixels, image.Width, palette, settings.Dither);
        return Compact(new PaletteImage(image.Width, image.Height, palette, indices, false));
    }

    static uint Normalized(uint value) => value >> 24 == 0 ? 0 : value;

    static PaletteImage? ExactPalette(ReadOnlySpan<uint> pixels, int width, int height, int maxColors)
    {
        var lookup = new Dictionary<uint, byte>();
        var palette = new List<uint>();
        var indices = new byte[pixels.Length];
        uint lastColor = 0;
        byte lastIndex = 0;
        var hasLast = false;
        for (var i = 0; i < pixels.Length; i++)
        {
            var color = Normalized(pixels[i]);
            if (hasLast && color == lastColor)
            {
                indices[i] = lastIndex;
                continue;
            }
            if (!lookup.TryGetValue(color, out var index))
            {
                if (palette.Count >= maxColors) return null;
                index = (byte)palette.Count;
                lookup[color] = index;
                palette.Add(color);
            }
            indices[i] = index;
            lastColor = color;
            lastIndex = index;
            hasLast = true;
        }
        return new PaletteImage(width, height, palette.ToArray(), indices, true);
    }

    struct Entry
    {
        public float R, G, B, A, Weight;

        public readonly float this[int channel] => channel switch
        {
            0 => R,
            1 => G,
            2 => B,
            _ => A,
        };
    }

    static int BinKey(uint v)
    {
        int r = (int)(v & 0xFF) >> 3, g = (int)((v >> 8) & 0xFF) >> 3, b = (int)((v >> 16) & 0xFF) >> 3, a = (int)(v >> 24) >> 5;
        return (r << 13) | (g << 8) | (b << 3) | a;
    }

    static Entry[] HistogramEntries(ReadOnlySpan<uint> pixels)
    {
        var counts = new int[BinCount];
        var sums = new long[BinCount * 4];
        foreach (var v in pixels)
        {
            if (v >> 24 == 0) continue;
            var key = BinKey(v);
            counts[key]++;
            var at = key * 4;
            sums[at] += v & 0xFF;
            sums[at + 1] += (v >> 8) & 0xFF;
            sums[at + 2] += (v >> 16) & 0xFF;
            sums[at + 3] += v >> 24;
        }
        var entries = new List<Entry>();
        for (var key = 0; key < BinCount; key++)
        {
            if (counts[key] == 0) continue;
            float n = counts[key];
            var at = key * 4;
            entries.Add(new Entry { R = sums[at] / n, G = sums[at + 1] / n, B = sums[at + 2] / n, A = sums[at + 3] / n, Weight = n });
        }
        return entries.ToArray();
    }

    struct Box
    {
        public int Start, End, Channel;
        public float Score;
    }

    static uint[] MedianCut(ReadOnlySpan<uint> pixels, int maxColors)
    {
        var entries = HistogramEntries(pixels);
        var hasTransparent = false;
        foreach (var v in pixels)
        {
            if (v >> 24 == 0)
            {
                hasTransparent = true;
                break;
            }
        }
        var target = maxColors - (hasTransparent ? 1 : 0);
        var palette = new List<uint>();
        if (hasTransparent) palette.Add(0);
        if (entries.Length == 0) return palette.Count == 0 ? [0] : palette.ToArray();

        Box MakeBox(int start, int end)
        {
            Span<float> lo = [255, 255, 255, 255];
            Span<float> hi = [0, 0, 0, 0];
            float weight = 0;
            for (var i = start; i < end; i++)
            {
                for (var c = 0; c < 4; c++)
                {
                    lo[c] = Math.Min(lo[c], entries[i][c]);
                    hi[c] = Math.Max(hi[c], entries[i][c]);
                }
                weight += entries[i].Weight;
            }
            int channel = 0;
            float range = -1;
            for (var c = 0; c < 4; c++)
            {
                if (hi[c] - lo[c] > range)
                {
                    range = hi[c] - lo[c];
                    channel = c;
                }
            }
            var splittable = end - start > 1 && range > 0;
            return new Box { Start = start, End = end, Channel = channel, Score = splittable ? range * MathF.Sqrt(weight) : -1 };
        }

        var boxes = new List<Box> { MakeBox(0, entries.Length) };
        while (boxes.Count < target)
        {
            var index = 0;
            for (var i = 1; i < boxes.Count; i++)
            {
                if (boxes[i].Score > boxes[index].Score) index = i;
            }
            if (boxes[index].Score <= 0) break;
            var box = boxes[index];
            var channel = box.Channel;
            Array.Sort(entries, box.Start, box.End - box.Start, Comparer<Entry>.Create((a, b) => a[channel].CompareTo(b[channel])));
            float total = 0;
            for (var i = box.Start; i < box.End; i++) total += entries[i].Weight;
            float running = 0;
            var split = box.Start + 1;
            for (var i = box.Start; i < box.End; i++)
            {
                running += entries[i].Weight;
                if (running >= total / 2)
                {
                    split = Math.Min(Math.Max(i + 1, box.Start + 1), box.End - 1);
                    break;
                }
            }
            boxes[index] = MakeBox(box.Start, split);
            boxes.Add(MakeBox(split, box.End));
        }

        foreach (var box in boxes)
        {
            float r = 0, g = 0, b = 0, a = 0, w = 0;
            for (var i = box.Start; i < box.End; i++)
            {
                var e = entries[i];
                r += e.R * e.Weight;
                g += e.G * e.Weight;
                b += e.B * e.Weight;
                a += e.A * e.Weight;
                w += e.Weight;
            }
            palette.Add(Pack(r / w, g / w, b / w, a / w));
        }
        return palette.ToArray();
    }

    static uint Pack(float r, float g, float b, float a)
    {
        static uint C(float v) => (uint)Math.Clamp(MathF.Round(v, MidpointRounding.AwayFromZero), 0, 255);
        var alpha = C(a);
        if (alpha == 0) return 0;
        return C(r) | (C(g) << 8) | (C(b) << 16) | (alpha << 24);
    }

    static (float R, float G, float B, float A) Unpack(uint v) => (v & 0xFF, (v >> 8) & 0xFF, (v >> 16) & 0xFF, v >> 24);

    static uint[] KMeans(ReadOnlySpan<uint> pixels, uint[] palette, int iterations)
    {
        var entries = HistogramEntries(pixels);
        if ((long)entries.Length * palette.Length > 40_000_000 || palette.Length <= 1) return palette;
        var centers = palette.Select(Unpack).ToArray();
        var fixedTransparent = palette[0] == 0;
        for (var round = 0; round < iterations; round++)
        {
            var sums = new float[centers.Length * 5];
            foreach (var e in entries)
            {
                var index = Nearest(e.R, e.G, e.B, e.A, centers, fixedTransparent);
                var at = index * 5;
                sums[at] += e.R * e.Weight;
                sums[at + 1] += e.G * e.Weight;
                sums[at + 2] += e.B * e.Weight;
                sums[at + 3] += e.A * e.Weight;
                sums[at + 4] += e.Weight;
            }
            for (var i = 0; i < centers.Length; i++)
            {
                var w = sums[i * 5 + 4];
                if (w <= 0 || (fixedTransparent && i == 0)) continue;
                centers[i] = (sums[i * 5] / w, sums[i * 5 + 1] / w, sums[i * 5 + 2] / w, sums[i * 5 + 3] / w);
            }
        }
        return centers.Select(c => Pack(c.R, c.G, c.B, c.A)).ToArray();
    }

    static int Nearest(float r, float g, float b, float a, (float R, float G, float B, float A)[] centers, bool skipTransparent)
    {
        var best = 0;
        var bestDistance = float.MaxValue;
        for (var i = 0; i < centers.Length; i++)
        {
            if (skipTransparent && i == 0) continue;
            var c = centers[i];
            float dr = c.R - r, dg = c.G - g, db = c.B - b, da = c.A - a;
            var d = 0.30f * dr * dr + 0.59f * dg * dg + 0.11f * db * db + 2 * da * da;
            if (d < bestDistance)
            {
                bestDistance = d;
                best = i;
            }
        }
        return best;
    }

    static byte[] Map(ReadOnlySpan<uint> pixels, int width, uint[] palette, bool dither)
    {
        var centers = palette.Select(Unpack).ToArray();
        var transparentIndex = Array.IndexOf(palette, 0u);
        var skipTransparent = transparentIndex == 0;
        var cache = new short[BinCount];
        Array.Fill(cache, (short)-1);
        var indices = new byte[pixels.Length];
        var height = pixels.Length / Math.Max(width, 1);

        int Lookup(float r, float g, float b, float a)
        {
            var key = BinKey(Pack(r, g, b, Math.Max(a, 1)));
            var cached = cache[key];
            if (cached >= 0) return cached;
            var index = Nearest(r, g, b, a, centers, skipTransparent);
            cache[key] = (short)index;
            return index;
        }

        if (!dither)
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                var v = pixels[i];
                if (v >> 24 == 0 && transparentIndex >= 0)
                {
                    indices[i] = (byte)transparentIndex;
                    continue;
                }
                var (r, g, b, a) = Unpack(v);
                indices[i] = (byte)Lookup(r, g, b, a);
            }
            return indices;
        }

        var current = new float[(width + 2) * 3];
        var next = new float[(width + 2) * 3];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = y * width + x;
                var v = pixels[i];
                if (v >> 24 == 0 && transparentIndex >= 0)
                {
                    indices[i] = (byte)transparentIndex;
                    continue;
                }
                var (sr, sg, sb, a) = Unpack(v);
                var e = (x + 1) * 3;
                var r = Math.Clamp(sr + current[e], 0, 255);
                var g = Math.Clamp(sg + current[e + 1], 0, 255);
                var b = Math.Clamp(sb + current[e + 2], 0, 255);
                var index = Lookup(r, g, b, a);
                indices[i] = (byte)index;
                var chosen = centers[index];
                float er = r - chosen.R, eg = g - chosen.G, eb = b - chosen.B;
                current[e + 3] += er * 7 / 16;
                current[e + 4] += eg * 7 / 16;
                current[e + 5] += eb * 7 / 16;
                next[e - 3] += er * 3 / 16;
                next[e - 2] += eg * 3 / 16;
                next[e - 1] += eb * 3 / 16;
                next[e] += er * 5 / 16;
                next[e + 1] += eg * 5 / 16;
                next[e + 2] += eb * 5 / 16;
                next[e + 3] += er / 16;
                next[e + 4] += eg / 16;
                next[e + 5] += eb / 16;
            }
            (current, next) = (next, current);
            Array.Clear(next);
        }
        return indices;
    }

    static PaletteImage Compact(PaletteImage image)
    {
        var used = new bool[image.Palette.Length];
        foreach (var index in image.Indices) used[index] = true;
        if (Array.TrueForAll(used, u => u)) return image;
        var remap = new byte[image.Palette.Length];
        var palette = new List<uint>();
        for (var i = 0; i < image.Palette.Length; i++)
        {
            if (!used[i]) continue;
            remap[i] = (byte)palette.Count;
            palette.Add(image.Palette[i]);
        }
        var indices = image.Indices.Select(i => remap[i]).ToArray();
        return new PaletteImage(image.Width, image.Height, palette.ToArray(), indices, image.IsExact);
    }
}
