using System.Buffers.Binary;
using System.IO.Compression;
using Smallarizo.Imaging.Metadata;

namespace Smallarizo.Imaging;

public static class PngWriter
{
    static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static byte[] Encode(RgbaImage image, byte[]? icc = null, double? dpi = null, byte[]? exif = null)
    {
        var alpha = image.HasTransparency;
        var channels = alpha ? 4 : 3;
        var rowBytes = image.Width * channels;
        var raw = new byte[(rowBytes + 1) * image.Height];
        var previous = new byte[rowBytes];
        var current = new byte[rowBytes];
        var candidate = new byte[rowBytes];
        var best = new byte[rowBytes];
        for (var y = 0; y < image.Height; y++)
        {
            var source = image.Pixels.AsSpan(y * image.Stride, image.Stride);
            if (alpha)
            {
                source.CopyTo(current);
            }
            else
            {
                for (int x = 0, s = 0, d = 0; x < image.Width; x++, s += 4, d += 3)
                {
                    current[d] = source[s];
                    current[d + 1] = source[s + 1];
                    current[d + 2] = source[s + 2];
                }
            }
            var bestFilter = 0;
            var bestScore = long.MaxValue;
            for (var filter = 0; filter <= 4; filter++)
            {
                Filter(filter, current, previous, candidate, channels);
                long score = 0;
                foreach (var b in candidate) score += b < 128 ? b : 256 - b;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestFilter = filter;
                    candidate.CopyTo(best, 0);
                }
            }
            var row = y * (rowBytes + 1);
            raw[row] = (byte)bestFilter;
            best.CopyTo(raw, row + 1);
            (previous, current) = (current, previous);
        }

        using var output = new MemoryStream(raw.Length / 2 + 1024);
        output.Write(Signature);
        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)image.Width);
        BinaryPrimitives.WriteUInt32BigEndian(header[4..], (uint)image.Height);
        header[8] = 8;
        header[9] = (byte)(alpha ? 6 : 2);
        PngFile.WriteChunk(output, "IHDR", header);
        WriteColor(output, icc);
        WritePhys(output, dpi);
        if (exif is { Length: > 0 }) PngFile.WriteChunk(output, "eXIf", exif);
        PngFile.WriteChunk(output, "IDAT", Deflate(raw));
        PngFile.WriteChunk(output, "IEND", []);
        return output.ToArray();
    }

    internal static void WriteColor(Stream output, byte[]? icc)
    {
        if (icc is { Length: > 0 } && !IccProfile.IsSrgb(icc))
        {
            using var body = new MemoryStream();
            body.Write("ICC Profile\0\0"u8);
            body.Write(Deflate(icc));
            PngFile.WriteChunk(output, "iCCP", body.ToArray());
        }
        else
        {
            PngFile.WriteChunk(output, "sRGB", [0]);
        }
    }

    internal static void WritePhys(Stream output, double? dpi)
    {
        if (dpi is not > 0) return;
        Span<byte> phys = stackalloc byte[9];
        var perMeter = (uint)Math.Round(dpi.Value / 0.0254);
        BinaryPrimitives.WriteUInt32BigEndian(phys, perMeter);
        BinaryPrimitives.WriteUInt32BigEndian(phys[4..], perMeter);
        phys[8] = 1;
        PngFile.WriteChunk(output, "pHYs", phys);
    }

    internal static byte[] Deflate(byte[] input)
    {
        using var output = new MemoryStream(input.Length / 2 + 64);
        using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, true))
        {
            zlib.Write(input);
        }
        return output.ToArray();
    }

    static void Filter(int type, byte[] row, byte[] previous, byte[] output, int bpp)
    {
        for (var i = 0; i < row.Length; i++)
        {
            int left = i >= bpp ? row[i - bpp] : 0;
            int up = previous[i];
            int upLeft = i >= bpp ? previous[i - bpp] : 0;
            output[i] = type switch
            {
                0 => row[i],
                1 => (byte)(row[i] - left),
                2 => (byte)(row[i] - up),
                3 => (byte)(row[i] - ((left + up) >> 1)),
                _ => (byte)(row[i] - Paeth(left, up, upLeft)),
            };
        }
    }

    static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }
}
