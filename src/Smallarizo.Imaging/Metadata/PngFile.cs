using System.Buffers.Binary;
using System.Text;

namespace Smallarizo.Imaging.Metadata;

public static class PngFile
{
    static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public readonly record struct Chunk(string Type, int Start, int Length);

    public static List<Chunk>? Chunks(ReadOnlySpan<byte> data)
    {
        if (data.Length < 8 || !data[..8].SequenceEqual(Signature)) return null;
        var chunks = new List<Chunk>();
        var at = 8;
        while (at + 12 <= data.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(data[at..]);
            if (length < 0 || at + 12L + length > data.Length) return null;
            var type = Encoding.ASCII.GetString(data.Slice(at + 4, 4));
            chunks.Add(new Chunk(type, at, length));
            at += 12 + length;
            if (type == "IEND") break;
        }
        return chunks;
    }

    public static ContainerMetadata Read(ReadOnlySpan<byte> data)
    {
        var result = new ContainerMetadata();
        foreach (var chunk in Chunks(data) ?? [])
        {
            var body = data.Slice(chunk.Start + 8, chunk.Length);
            switch (chunk.Type)
            {
                case "acTL" when body.Length >= 4 && BinaryPrimitives.ReadUInt32BigEndian(body) > 1:
                    result.IsAnimated = true;
                    break;
                case "eXIf":
                    result.Exif = body.ToArray();
                    break;
                case "pHYs" when body.Length >= 9 && body[8] == 1:
                    var perMeter = BinaryPrimitives.ReadUInt32BigEndian(body);
                    if (perMeter > 0) result.Dpi = perMeter * 0.0254;
                    break;
                case "iCCP":
                    var zero = body.IndexOf((byte)0);
                    if (zero > 0 && zero + 2 < body.Length)
                    {
                        try
                        {
                            using var input = new MemoryStream(body[(zero + 2)..].ToArray());
                            using var inflate = new System.IO.Compression.ZLibStream(input, System.IO.Compression.CompressionMode.Decompress);
                            using var profile = new MemoryStream();
                            inflate.CopyTo(profile);
                            result.Icc = profile.ToArray();
                        }
                        catch (InvalidDataException)
                        {
                        }
                    }
                    break;
            }
        }
        return result;
    }

    public static void WriteChunk(Stream output, string type, ReadOnlySpan<byte> body)
    {
        Span<byte> header = stackalloc byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)body.Length);
        Encoding.ASCII.GetBytes(type, header[4..]);
        output.Write(header);
        output.Write(body);
        var crc = Crc32.Update(0xFFFFFFFFu, header[4..]);
        crc = Crc32.Update(crc, body) ^ 0xFFFFFFFFu;
        Span<byte> tail = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(tail, crc);
        output.Write(tail);
    }

    public static byte[]? StripPrivate(byte[] png)
    {
        var chunks = Chunks(png);
        if (chunks == null) return null;
        using var output = new MemoryStream(png.Length);
        output.Write(Signature);
        foreach (var chunk in chunks)
        {
            var body = png.AsSpan(chunk.Start + 8, chunk.Length);
            if (chunk.Type == "eXIf")
            {
                var stripped = ExifCodec.Stripped(ExifCodec.Parse(body));
                if (stripped != null) WriteChunk(output, "eXIf", stripped);
                continue;
            }
            if (chunk.Type == "iTXt" && body.StartsWith("XML:com.adobe.xmp\0"u8)) continue;
            output.Write(png, chunk.Start, chunk.Length + 12);
        }
        return output.ToArray();
    }
}
