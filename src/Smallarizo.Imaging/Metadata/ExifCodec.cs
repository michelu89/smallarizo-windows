using System.Buffers.Binary;

namespace Smallarizo.Imaging.Metadata;

public static class ExifCodec
{
    static readonly int[] TypeSizes = [0, 1, 1, 2, 4, 8, 1, 1, 2, 4, 8, 4, 8];

    static readonly HashSet<ushort> StructureTags =
    [
        0x00FE, 0x00FF, 0x0100, 0x0101, 0x0102, 0x0103, 0x0106, 0x0107, 0x0108, 0x0109, 0x010A, 0x0111, 0x0115, 0x0116,
        0x0117, 0x0118, 0x0119, 0x011C, 0x0122, 0x0123, 0x0124, 0x0125, 0x013D, 0x013E, 0x013F, 0x0140, 0x0141, 0x0142,
        0x0143, 0x0144, 0x0145, 0x0146, 0x014A, 0x0152, 0x0153, 0x0154, 0x0155, 0x0156, 0x015B, 0x0200, 0x0201, 0x0202,
        0x0211, 0x0212, 0x0213, 0x0214, 0x02BC, 0x8773, 0x83BB, 0x8649, 0x935C, 0xC612, 0xC614,
    ];

    static readonly HashSet<ushort> PrivateTags = [Tags.BodySerialNumber, Tags.LensSerialNumber, Tags.CameraOwnerName];

    public static ExifData? Parse(ReadOnlySpan<byte> tiff)
    {
        if (tiff.Length < 8) return null;
        bool little;
        if (tiff[0] == 'I' && tiff[1] == 'I') little = true;
        else if (tiff[0] == 'M' && tiff[1] == 'M') little = false;
        else return null;
        if (U16(tiff, 2, little) != 42) return null;
        var data = new ExifData();
        var ifd0 = U32(tiff, 4, little);
        var primary = ReadIfd(tiff, ifd0, little);
        if (primary == null) return null;
        foreach (var entry in primary)
        {
            if (entry.Tag == Tags.ExifPointer && entry.Value.Length >= 4)
            {
                data.Exif.AddRange(ReadIfd(tiff, BinaryPrimitives.ReadUInt32LittleEndian(entry.Value), little) ?? []);
            }
            else if (entry.Tag == Tags.GpsPointer && entry.Value.Length >= 4)
            {
                data.Gps.AddRange(ReadIfd(tiff, BinaryPrimitives.ReadUInt32LittleEndian(entry.Value), little) ?? []);
            }
            else if (entry.Tag != Tags.InteropPointer)
            {
                data.Primary.Add(entry);
            }
        }
        data.Exif.RemoveAll(e => e.Tag == Tags.InteropPointer);
        return data;
    }

    static List<ExifEntry>? ReadIfd(ReadOnlySpan<byte> tiff, uint offset, bool little)
    {
        if (offset < 8 || offset + 2 > tiff.Length) return null;
        int count = U16(tiff, (int)offset, little);
        if (offset + 2 + count * 12L > tiff.Length) return null;
        var entries = new List<ExifEntry>(count);
        for (var i = 0; i < count; i++)
        {
            var at = (int)offset + 2 + i * 12;
            var tag = U16(tiff, at, little);
            var type = U16(tiff, at + 2, little);
            var n = U32(tiff, at + 4, little);
            if (type == 0 || type >= TypeSizes.Length) continue;
            var unit = TypeSizes[type];
            var size = (long)unit * n;
            if (size > 16_000_000) continue;
            int start;
            if (size <= 4)
            {
                start = at + 8;
            }
            else
            {
                var pointer = U32(tiff, at + 8, little);
                if (pointer + size > tiff.Length) continue;
                start = (int)pointer;
            }
            var value = tiff.Slice(start, (int)size).ToArray();
            if (!little) Normalize(value, type);
            entries.Add(new ExifEntry(tag, type, n, value));
        }
        return entries;
    }

    static void Normalize(byte[] value, ushort type)
    {
        var unit = type switch
        {
            3 or 8 => 2,
            4 or 9 or 11 or 5 or 10 => 4,
            12 => 8,
            _ => 1,
        };
        if (unit == 1) return;
        for (var i = 0; i + unit <= value.Length; i += unit) Array.Reverse(value, i, unit);
    }

    static ushort U16(ReadOnlySpan<byte> data, int at, bool little) =>
        little ? BinaryPrimitives.ReadUInt16LittleEndian(data[at..]) : BinaryPrimitives.ReadUInt16BigEndian(data[at..]);

    static uint U32(ReadOnlySpan<byte> data, int at, bool little) =>
        little ? BinaryPrimitives.ReadUInt32LittleEndian(data[at..]) : BinaryPrimitives.ReadUInt32BigEndian(data[at..]);

    public static byte[]? ForReencode(ExifData? source, double? dpi)
    {
        if (source == null) return null;
        var primary = source.Primary
            .Where(e => !StructureTags.Contains(e.Tag) && e.Tag is not (Tags.HostComputer or Tags.Orientation or Tags.XResolution
                or Tags.YResolution or Tags.ResolutionUnit))
            .ToList();
        primary.Add(Short(Tags.Orientation, 1));
        if (dpi is > 0)
        {
            primary.Add(Rational(Tags.XResolution, dpi.Value));
            primary.Add(Rational(Tags.YResolution, dpi.Value));
            primary.Add(Short(Tags.ResolutionUnit, 2));
        }
        var exif = source.Exif
            .Where(e => !PrivateTags.Contains(e.Tag) && e.Tag is not (Tags.MakerNote or Tags.SubjectArea or Tags.PixelXDimension
                or Tags.PixelYDimension))
            .ToList();
        return Write(primary, exif, null);
    }

    public static byte[]? Stripped(ExifData? source)
    {
        if (source == null) return null;
        var primary = source.Primary.Where(e => !StructureTags.Contains(e.Tag)).ToList();
        var exif = source.Exif.Where(e => !PrivateTags.Contains(e.Tag) && e.Tag != Tags.MakerNote).ToList();
        return Write(primary, exif, null);
    }

    public static bool HasPrivateData(ExifData? source) =>
        source != null && (source.Gps.Count > 0 || source.Exif.Any(e => PrivateTags.Contains(e.Tag)));

    static ExifEntry Short(ushort tag, ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        return new ExifEntry(tag, 3, 1, bytes);
    }

    static ExifEntry Rational(ushort tag, double value)
    {
        var bytes = new byte[8];
        var denominator = 10000u;
        var numerator = (uint)Math.Clamp(Math.Round(value * denominator), 1, uint.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, numerator);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), denominator);
        return new ExifEntry(tag, 5, 1, bytes);
    }

    public static byte[] Write(List<ExifEntry> primary, List<ExifEntry> exif, List<ExifEntry>? gps)
    {
        var ifd0 = primary.Where(e => e.Tag is not (Tags.ExifPointer or Tags.GpsPointer or Tags.InteropPointer)).ToList();
        var hasExif = exif.Count > 0;
        var hasGps = gps is { Count: > 0 };
        if (hasExif) ifd0.Add(new ExifEntry(Tags.ExifPointer, 4, 1, new byte[4]));
        if (hasGps) ifd0.Add(new ExifEntry(Tags.GpsPointer, 4, 1, new byte[4]));
        ifd0.Sort((a, b) => a.Tag.CompareTo(b.Tag));
        var exifSorted = exif.OrderBy(e => e.Tag).ToList();
        var gpsSorted = (gps ?? []).OrderBy(e => e.Tag).ToList();

        static int IfdSize(List<ExifEntry> entries) => 2 + entries.Count * 12 + 4;
        static int DataSize(List<ExifEntry> entries) => entries.Sum(e => e.Value.Length > 4 ? (e.Value.Length + 1) & ~1 : 0);

        var ifd0Offset = 8;
        var exifOffset = ifd0Offset + IfdSize(ifd0) + DataSize(ifd0);
        var gpsOffset = exifOffset + (hasExif ? IfdSize(exifSorted) + DataSize(exifSorted) : 0);
        var total = gpsOffset + (hasGps ? IfdSize(gpsSorted) + DataSize(gpsSorted) : 0);
        var output = new byte[total];
        output[0] = (byte)'I';
        output[1] = (byte)'I';
        BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(2), 42);
        BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(4), (uint)ifd0Offset);

        for (var i = 0; i < ifd0.Count; i++)
        {
            if (ifd0[i].Tag == Tags.ExifPointer) ifd0[i] = PointerEntry(Tags.ExifPointer, exifOffset);
            else if (ifd0[i].Tag == Tags.GpsPointer) ifd0[i] = PointerEntry(Tags.GpsPointer, gpsOffset);
        }
        WriteIfd(output, ifd0Offset, ifd0);
        if (hasExif) WriteIfd(output, exifOffset, exifSorted);
        if (hasGps) WriteIfd(output, gpsOffset, gpsSorted);
        return output;
    }

    static ExifEntry PointerEntry(ushort tag, int offset)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)offset);
        return new ExifEntry(tag, 4, 1, bytes);
    }

    static void WriteIfd(byte[] output, int offset, List<ExifEntry> entries)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(offset), (ushort)entries.Count);
        var data = offset + 2 + entries.Count * 12 + 4;
        for (var i = 0; i < entries.Count; i++)
        {
            var at = offset + 2 + i * 12;
            var entry = entries[i];
            BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(at), entry.Tag);
            BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(at + 2), entry.Type);
            BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(at + 4), entry.Count);
            if (entry.Value.Length <= 4)
            {
                entry.Value.CopyTo(output, at + 8);
            }
            else
            {
                BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(at + 8), (uint)data);
                entry.Value.CopyTo(output, data);
                data += (entry.Value.Length + 1) & ~1;
            }
        }
        BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(offset + 2 + entries.Count * 12), 0);
    }
}
