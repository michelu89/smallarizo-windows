using System.Buffers.Binary;
using System.Text;

namespace Smallarizo.Imaging.Metadata;

public static class IccProfile
{
    public static bool IsSrgb(byte[] icc)
    {
        if (icc.Length < 132) return false;
        var count = BinaryPrimitives.ReadUInt32BigEndian(icc.AsSpan(128));
        for (var i = 0; i < count && 132 + i * 12 + 12 <= icc.Length; i++)
        {
            var at = 132 + i * 12;
            if (Encoding.ASCII.GetString(icc, at, 4) != "desc") continue;
            var offset = (int)BinaryPrimitives.ReadUInt32BigEndian(icc.AsSpan(at + 4));
            var size = (int)BinaryPrimitives.ReadUInt32BigEndian(icc.AsSpan(at + 8));
            if (offset < 0 || size <= 0 || offset + size > icc.Length) return false;
            var text = Encoding.ASCII.GetString(icc, offset, size).Replace("\0", "");
            return text.Contains("sRGB", StringComparison.OrdinalIgnoreCase) || text.Contains("IEC61966-2", StringComparison.Ordinal);
        }
        return false;
    }
}
