using System.Buffers.Binary;
using System.Text;

namespace Smallarizo.Imaging.Metadata;

public sealed class ExifData
{
    public List<ExifEntry> Primary { get; } = [];
    public List<ExifEntry> Exif { get; } = [];
    public List<ExifEntry> Gps { get; } = [];

    public ExifEntry? Find(ushort tag) => Primary.FirstOrDefault(e => e.Tag == tag) ?? Exif.FirstOrDefault(e => e.Tag == tag);

    public int Orientation
    {
        get
        {
            var entry = Primary.FirstOrDefault(e => e.Tag == Tags.Orientation);
            if (entry == null || entry.Value.Length < 2) return 1;
            int value = BinaryPrimitives.ReadUInt16LittleEndian(entry.Value);
            return value is >= 1 and <= 8 ? value : 1;
        }
    }

    public string UserComment
    {
        get
        {
            var entry = Exif.FirstOrDefault(e => e.Tag == Tags.UserComment);
            if (entry == null || entry.Value.Length <= 8) return "";
            var body = entry.Value.AsSpan(8);
            var prefix = Encoding.ASCII.GetString(entry.Value, 0, 8);
            var text = prefix.StartsWith("UNICODE", StringComparison.Ordinal)
                ? Encoding.Unicode.GetString(body)
                : Encoding.UTF8.GetString(body);
            return text.TrimEnd('\0', ' ');
        }
    }
}
