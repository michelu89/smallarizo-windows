using System.Buffers.Binary;
using System.IO.Compression;

namespace Smallarizo.Tools;

static class TrayIconCommand
{
    static readonly int[] Sizes = [16, 20, 24, 32, 40, 48, 64];

    public static int Run(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var segments = Outline();
        var fold = Fold();
        WriteIco(Path.Combine(outDir, "TrayLight.ico"), segments, fold, 0x1C, 0x1C, 0x1C);
        WriteIco(Path.Combine(outDir, "TrayDark.ico"), segments, fold, 0xFF, 0xFF, 0xFF);
        Console.WriteLine("tray icons written");
        return 0;
    }

    readonly record struct Segment(double X1, double Y1, double X2, double Y2, double HalfWidth);

    static List<Segment> Outline()
    {
        var points = new List<(double X, double Y)> { (4, 2.5), (10.6, 2.5), (14, 5.9) };
        points.AddRange(Quadratic((14, 5.9), (11.6, 9.2), (14, 15.5)));
        points.Add((4, 15.5));
        points.AddRange(Quadratic((4, 15.5), (6.4, 9), (4, 2.5)));
        return Polyline(points, 0.8);
    }

    static List<Segment> Fold() => Polyline([(10.6, 2.5), (10.6, 5.9), (14, 5.9)], 0.7);

    static IEnumerable<(double X, double Y)> Quadratic((double X, double Y) a, (double X, double Y) c, (double X, double Y) b)
    {
        const int steps = 24;
        for (var i = 1; i <= steps; i++)
        {
            var t = i / (double)steps;
            var u = 1 - t;
            yield return (u * u * a.X + 2 * u * t * c.X + t * t * b.X, u * u * a.Y + 2 * u * t * c.Y + t * t * b.Y);
        }
    }

    static List<Segment> Polyline(List<(double X, double Y)> points, double halfWidth)
    {
        var list = new List<Segment>();
        for (var i = 1; i < points.Count; i++) list.Add(new Segment(points[i - 1].X, points[i - 1].Y, points[i].X, points[i].Y, halfWidth));
        return list;
    }

    static double Distance(Segment s, double px, double py)
    {
        var dx = s.X2 - s.X1;
        var dy = s.Y2 - s.Y1;
        var length = dx * dx + dy * dy;
        var t = length == 0 ? 0 : Math.Clamp(((px - s.X1) * dx + (py - s.Y1) * dy) / length, 0, 1);
        var x = s.X1 + t * dx - px;
        var y = s.Y1 + t * dy - py;
        return Math.Sqrt(x * x + y * y);
    }

    static byte[] Render(int size, List<Segment> outline, List<Segment> fold, byte r, byte g, byte b)
    {
        var scale = 18.0 / size;
        var widen = size <= 20 ? 1.12 : 1.0;
        var pixels = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var hits = 0;
                for (var sy = 0; sy < 4; sy++)
                {
                    for (var sx = 0; sx < 4; sx++)
                    {
                        var px = (x + (sx + 0.5) / 4) * scale;
                        var py = (y + (sy + 0.5) / 4) * scale;
                        if (outline.Concat(fold).Any(s => Distance(s, px, py) <= s.HalfWidth * widen)) hits++;
                    }
                }
                var index = (y * size + x) * 4;
                pixels[index] = r;
                pixels[index + 1] = g;
                pixels[index + 2] = b;
                pixels[index + 3] = (byte)(hits * 255 / 16);
            }
        }
        return pixels;
    }

    static void WriteIco(string path, List<Segment> outline, List<Segment> fold, byte r, byte g, byte b)
    {
        var images = Sizes.Select(size => (size, Png(size, Render(size, outline, fold, r, g, b)))).ToList();
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)images.Count);
        var offset = 6 + 16 * images.Count;
        foreach (var (size, data) in images)
        {
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(data.Length);
            writer.Write(offset);
            offset += data.Length;
        }
        foreach (var (_, data) in images) writer.Write(data);
    }

    static byte[] Png(int size, byte[] rgba)
    {
        using var output = new MemoryStream();
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, size);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), size);
        header[8] = 8;
        header[9] = 6;
        Chunk(output, "IHDR", header);
        using var raw = new MemoryStream();
        using (var zlib = new ZLibStream(raw, CompressionLevel.SmallestSize, true))
        {
            for (var y = 0; y < size; y++)
            {
                zlib.WriteByte(0);
                zlib.Write(rgba, y * size * 4, size * 4);
            }
        }
        Chunk(output, "IDAT", raw.ToArray());
        Chunk(output, "IEND", []);
        return output.ToArray();
    }

    static void Chunk(Stream stream, string type, byte[] data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        stream.Write(length);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);
        stream.Write(data);
        var crc = Crc(Crc(0xFFFFFFFFu, typeBytes), data) ^ 0xFFFFFFFFu;
        Span<byte> sum = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(sum, crc);
        stream.Write(sum);
    }

    static uint Crc(uint crc, byte[] data)
    {
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }
        return crc;
    }
}
