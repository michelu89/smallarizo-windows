using System.Buffers.Binary;
using System.Text;

namespace Smallarizo.Imaging.Metadata;

public static class HeifFile
{
    public static byte[]? Exif(ReadOnlySpan<byte> data)
    {
        var meta = FindBox(data, 0, data.Length, "meta");
        if (meta == null) return null;
        var (metaStart, metaEnd) = meta.Value;
        metaStart += 4;
        var iinf = FindBox(data, metaStart, metaEnd, "iinf");
        var iloc = FindBox(data, metaStart, metaEnd, "iloc");
        if (iinf == null || iloc == null) return null;
        var exifId = ExifItem(data, iinf.Value.Start, iinf.Value.End);
        if (exifId == null) return null;
        var extent = Locate(data, iloc.Value.Start, iloc.Value.End, exifId.Value);
        if (extent == null) return null;
        var (offset, length) = extent.Value;
        if (offset < 0 || length < 8 || offset + length > data.Length) return null;
        var payload = data.Slice((int)offset, (int)length);
        var headerOffset = (int)BinaryPrimitives.ReadUInt32BigEndian(payload);
        if (4 + headerOffset >= payload.Length) return null;
        return payload[(4 + headerOffset)..].ToArray();
    }

    static (int Start, int End)? FindBox(ReadOnlySpan<byte> data, int start, int end, string type)
    {
        var at = start;
        while (at + 8 <= end)
        {
            long size = BinaryPrimitives.ReadUInt32BigEndian(data[at..]);
            var header = 8;
            if (size == 1 && at + 16 <= end)
            {
                size = (long)BinaryPrimitives.ReadUInt64BigEndian(data[(at + 8)..]);
                header = 16;
            }
            else if (size == 0)
            {
                size = end - at;
            }
            if (size < header || at + size > end) return null;
            if (Encoding.ASCII.GetString(data.Slice(at + 4, 4)) == type) return (at + header, (int)(at + size));
            at += (int)size;
        }
        return null;
    }

    static uint? ExifItem(ReadOnlySpan<byte> data, int start, int end)
    {
        if (start + 4 > end) return null;
        var version = data[start];
        var at = start + 4;
        uint count;
        if (version == 0)
        {
            count = BinaryPrimitives.ReadUInt16BigEndian(data[at..]);
            at += 2;
        }
        else
        {
            count = BinaryPrimitives.ReadUInt32BigEndian(data[at..]);
            at += 4;
        }
        for (var i = 0; i < count && at + 8 <= end; i++)
        {
            var size = (int)BinaryPrimitives.ReadUInt32BigEndian(data[at..]);
            if (size < 8 || at + size > end) return null;
            if (Encoding.ASCII.GetString(data.Slice(at + 4, 4)) == "infe")
            {
                var body = at + 8;
                var infeVersion = data[body];
                var p = body + 4;
                if (infeVersion >= 2)
                {
                    uint id;
                    if (infeVersion == 2)
                    {
                        id = BinaryPrimitives.ReadUInt16BigEndian(data[p..]);
                        p += 2;
                    }
                    else
                    {
                        id = BinaryPrimitives.ReadUInt32BigEndian(data[p..]);
                        p += 4;
                    }
                    p += 2;
                    if (p + 4 <= at + size && data.Slice(p, 4).SequenceEqual("Exif"u8)) return id;
                }
            }
            at += size;
        }
        return null;
    }

    static (long Offset, long Length)? Locate(ReadOnlySpan<byte> data, int start, int end, uint item)
    {
        var version = data[start];
        var at = start + 4;
        var sizes = data[at];
        var more = data[at + 1];
        int offsetSize = sizes >> 4, lengthSize = sizes & 15, baseSize = more >> 4, indexSize = version is 1 or 2 ? more & 15 : 0;
        at += 2;
        uint count;
        if (version < 2)
        {
            count = BinaryPrimitives.ReadUInt16BigEndian(data[at..]);
            at += 2;
        }
        else
        {
            count = BinaryPrimitives.ReadUInt32BigEndian(data[at..]);
            at += 4;
        }
        for (var i = 0; i < count && at < end; i++)
        {
            uint id;
            if (version < 2)
            {
                id = BinaryPrimitives.ReadUInt16BigEndian(data[at..]);
                at += 2;
            }
            else
            {
                id = BinaryPrimitives.ReadUInt32BigEndian(data[at..]);
                at += 4;
            }
            var method = 0;
            if (version is 1 or 2)
            {
                method = BinaryPrimitives.ReadUInt16BigEndian(data[at..]) & 15;
                at += 2;
            }
            at += 2;
            var baseOffset = ReadSized(data, ref at, baseSize);
            int extents = BinaryPrimitives.ReadUInt16BigEndian(data[at..]);
            at += 2;
            long firstOffset = 0, totalLength = 0;
            for (var e = 0; e < extents; e++)
            {
                if (indexSize > 0) ReadSized(data, ref at, indexSize);
                var offset = ReadSized(data, ref at, offsetSize);
                var length = ReadSized(data, ref at, lengthSize);
                if (e == 0) firstOffset = offset;
                totalLength += length;
            }
            if (id == item && method == 0 && extents == 1) return (baseOffset + firstOffset, totalLength);
        }
        return null;
    }

    static long ReadSized(ReadOnlySpan<byte> data, ref int at, int size)
    {
        long value = size switch
        {
            4 => BinaryPrimitives.ReadUInt32BigEndian(data[at..]),
            8 => (long)BinaryPrimitives.ReadUInt64BigEndian(data[at..]),
            _ => 0,
        };
        at += size;
        return value;
    }
}
