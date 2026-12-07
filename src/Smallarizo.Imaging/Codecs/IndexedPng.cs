using System.Buffers.Binary;
using Smallarizo.Imaging.Metadata;

namespace Smallarizo.Imaging;

public static class IndexedPng
{
    public static byte[] Encode(PaletteImage image, double? dpi = null, byte[]? icc = null, byte[]? exif = null)
    {
        if (image.Palette.Length is 0 or > 256) throw new ArgumentException("palette must have 1–256 entries");
        var order = Enumerable.Range(0, image.Palette.Length)
            .OrderBy(i => image.Palette[i] >> 24 == 255 ? 1 : 0)
            .ThenBy(i => i)
            .ToArray();
        var remap = new byte[image.Palette.Length];
        for (var n = 0; n < order.Length; n++) remap[order[n]] = (byte)n;
        var palette = order.Select(i => image.Palette[i]).ToArray();
        var translucent = Array.FindIndex(palette, c => c >> 24 == 255);
        if (translucent < 0) translucent = palette.Length;
        var bitDepth = palette.Length switch
        {
            <= 2 => 1,
            <= 4 => 2,
            <= 16 => 4,
            _ => 8,
        };
        var rowBytes = (image.Width * bitDepth + 7) / 8;
        var raw = new byte[(rowBytes + 1) * image.Height];
        for (var y = 0; y < image.Height; y++)
        {
            var rowStart = y * (rowBytes + 1) + 1;
            var src = y * image.Width;
            if (bitDepth == 8)
            {
                for (var x = 0; x < image.Width; x++) raw[rowStart + x] = remap[image.Indices[src + x]];
            }
            else
            {
                var perByte = 8 / bitDepth;
                for (var x = 0; x < image.Width; x++)
                {
                    var value = remap[image.Indices[src + x]];
                    var shift = (perByte - 1 - x % perByte) * bitDepth;
                    raw[rowStart + x / perByte] |= (byte)(value << shift);
                }
            }
        }

        using var output = new MemoryStream(raw.Length / 2 + 1024);
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)image.Width);
        BinaryPrimitives.WriteUInt32BigEndian(header[4..], (uint)image.Height);
        header[8] = (byte)bitDepth;
        header[9] = 3;
        PngFile.WriteChunk(output, "IHDR", header);
        PngWriter.WriteColor(output, icc);
        PngWriter.WritePhys(output, dpi);
        if (exif is { Length: > 0 }) PngFile.WriteChunk(output, "eXIf", exif);
        var plte = new byte[palette.Length * 3];
        for (var i = 0; i < palette.Length; i++)
        {
            plte[i * 3] = (byte)(palette[i] & 0xFF);
            plte[i * 3 + 1] = (byte)((palette[i] >> 8) & 0xFF);
            plte[i * 3 + 2] = (byte)((palette[i] >> 16) & 0xFF);
        }
        PngFile.WriteChunk(output, "PLTE", plte);
        if (translucent > 0) PngFile.WriteChunk(output, "tRNS", palette.Take(translucent).Select(c => (byte)(c >> 24)).ToArray());
        PngFile.WriteChunk(output, "IDAT", PngWriter.Deflate(raw));
        PngFile.WriteChunk(output, "IEND", []);
        return output.ToArray();
    }
}
