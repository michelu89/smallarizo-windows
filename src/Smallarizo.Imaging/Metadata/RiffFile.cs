using System.Buffers.Binary;
using System.Text;

namespace Smallarizo.Imaging.Metadata;

public static class RiffFile
{
    public static ContainerMetadata ReadWebp(ReadOnlySpan<byte> data)
    {
        var result = new ContainerMetadata();
        if (data.Length < 12 || !data[..4].SequenceEqual("RIFF"u8) || !data.Slice(8, 4).SequenceEqual("WEBP"u8)) return result;
        var at = 12;
        while (at + 8 <= data.Length)
        {
            var type = Encoding.ASCII.GetString(data.Slice(at, 4));
            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(data[(at + 4)..]);
            if (length < 0 || at + 8L + length > data.Length) break;
            var body = data.Slice(at + 8, length);
            if (type == "EXIF") result.Exif = body.StartsWith("Exif\0\0"u8) ? body[6..].ToArray() : body.ToArray();
            else if (type == "ICCP") result.Icc = body.ToArray();
            at += 8 + length + (length & 1);
        }
        return result;
    }
}
