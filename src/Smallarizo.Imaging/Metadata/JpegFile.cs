using System.Buffers.Binary;

namespace Smallarizo.Imaging.Metadata;

public static class JpegFile
{
    static readonly byte[] ExifHeader = "Exif\0\0"u8.ToArray();
    static readonly byte[] XmpHeader = "http://ns.adobe.com/xap/1.0/\0"u8.ToArray();
    static readonly byte[] IccHeader = "ICC_PROFILE\0"u8.ToArray();
    static readonly byte[] PhotoshopHeader = "Photoshop 3.0\0"u8.ToArray();

    public readonly record struct Segment(byte Marker, int Start, int Length);

    public static List<Segment>? Segments(ReadOnlySpan<byte> data, out int scanStart)
    {
        scanStart = -1;
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8) return null;
        var segments = new List<Segment>();
        var at = 2;
        while (at + 4 <= data.Length)
        {
            if (data[at] != 0xFF) return null;
            var marker = data[at + 1];
            if (marker == 0xFF)
            {
                at++;
                continue;
            }
            if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7))
            {
                at += 2;
                continue;
            }
            if (marker == 0xD9) return null;
            int length = BinaryPrimitives.ReadUInt16BigEndian(data[(at + 2)..]);
            if (length < 2 || at + 2 + length > data.Length) return null;
            if (marker == 0xDA)
            {
                scanStart = at;
                return segments;
            }
            segments.Add(new Segment(marker, at, length + 2));
            at += 2 + length;
        }
        return null;
    }

    static bool Starts(ReadOnlySpan<byte> data, Segment segment, byte[] header) =>
        segment.Length - 4 >= header.Length && data.Slice(segment.Start + 4, header.Length).SequenceEqual(header);

    public static ContainerMetadata Read(ReadOnlySpan<byte> data)
    {
        var result = new ContainerMetadata();
        var segments = Segments(data, out _);
        if (segments == null) return result;
        var iccParts = new SortedDictionary<int, byte[]>();
        foreach (var segment in segments)
        {
            var body = data.Slice(segment.Start + 4, segment.Length - 4);
            if (segment.Marker == 0xE1 && Starts(data, segment, ExifHeader) && result.Exif == null)
            {
                result.Exif = body[ExifHeader.Length..].ToArray();
            }
            else if (segment.Marker == 0xE2 && Starts(data, segment, IccHeader) && body.Length > IccHeader.Length + 2)
            {
                iccParts[body[IccHeader.Length]] = body[(IccHeader.Length + 2)..].ToArray();
            }
            else if (segment.Marker == 0xED && Starts(data, segment, PhotoshopHeader) && result.Iptc == null)
            {
                result.Iptc = body.ToArray();
            }
            else if (segment.Marker == 0xE0 && body.Length >= 12 && body[..5].SequenceEqual("JFIF\0"u8))
            {
                var unit = body[7];
                int density = BinaryPrimitives.ReadUInt16BigEndian(body[8..]);
                if (unit == 1 && density > 0) result.Dpi = density;
                else if (unit == 2 && density > 0) result.Dpi = density * 2.54;
            }
        }
        if (iccParts.Count > 0) result.Icc = iccParts.Values.SelectMany(p => p).ToArray();
        if (result.Dpi == null && result.Exif != null)
        {
            var exif = ExifCodec.Parse(result.Exif);
            var x = exif?.Primary.FirstOrDefault(e => e.Tag == Tags.XResolution);
            if (x is { Value.Length: 8 })
            {
                var n = BinaryPrimitives.ReadUInt32LittleEndian(x.Value);
                var d = BinaryPrimitives.ReadUInt32LittleEndian(x.Value.AsSpan(4));
                if (d > 0 && n > 0) result.Dpi = (double)n / d;
            }
        }
        return result;
    }

    public static byte[] Embed(byte[] jpeg, byte[]? exif, byte[]? iptc, double? dpi)
    {
        var segments = Segments(jpeg, out var scan);
        if (segments == null || scan < 0) return jpeg;
        using var output = new MemoryStream(jpeg.Length + (exif?.Length ?? 0) + (iptc?.Length ?? 0) + 64);
        output.Write(jpeg, 0, 2);
        var insertAt = 2;
        foreach (var segment in segments)
        {
            if (segment.Marker is 0xE0 or 0xE2) insertAt = segment.Start + segment.Length;
            else break;
        }
        foreach (var segment in segments.Where(s => s.Start + s.Length <= insertAt))
        {
            if (segment.Marker == 0xE0 && dpi is > 0 && segment.Length >= 18 && jpeg.AsSpan(segment.Start + 4, 5).SequenceEqual("JFIF\0"u8))
            {
                var copy = jpeg.AsSpan(segment.Start, segment.Length).ToArray();
                var density = (ushort)Math.Clamp(Math.Round(dpi.Value), 1, 65535);
                copy[11] = 1;
                BinaryPrimitives.WriteUInt16BigEndian(copy.AsSpan(12), density);
                BinaryPrimitives.WriteUInt16BigEndian(copy.AsSpan(14), density);
                output.Write(copy);
            }
            else
            {
                output.Write(jpeg, segment.Start, segment.Length);
            }
        }
        if (exif is { Length: > 0 } && exif.Length + ExifHeader.Length + 2 <= 65535)
        {
            WriteSegment(output, 0xE1, [.. ExifHeader, .. exif]);
        }
        if (iptc is { Length: > 0 } && iptc.Length + 2 <= 65535) WriteSegment(output, 0xED, iptc);
        output.Write(jpeg, insertAt, jpeg.Length - insertAt);
        return output.ToArray();
    }

    static void WriteSegment(Stream output, byte marker, byte[] body)
    {
        Span<byte> header = [0xFF, marker, 0, 0];
        BinaryPrimitives.WriteUInt16BigEndian(header[2..], (ushort)(body.Length + 2));
        output.Write(header);
        output.Write(body);
    }

    public static byte[]? StripPrivate(byte[] jpeg)
    {
        var segments = Segments(jpeg, out var scan);
        if (segments == null || scan < 0) return null;
        using var output = new MemoryStream(jpeg.Length);
        output.Write(jpeg, 0, 2);
        foreach (var segment in segments)
        {
            if (segment.Marker == 0xE1 && Starts(jpeg, segment, XmpHeader)) continue;
            if (segment.Marker == 0xE1 && Starts(jpeg, segment, ExifHeader))
            {
                var exif = ExifCodec.Parse(jpeg.AsSpan(segment.Start + 4 + ExifHeader.Length, segment.Length - 4 - ExifHeader.Length));
                var stripped = ExifCodec.Stripped(exif);
                if (stripped != null && stripped.Length + ExifHeader.Length + 2 <= 65535) WriteSegment(output, 0xE1, [.. ExifHeader, .. stripped]);
                continue;
            }
            output.Write(jpeg, segment.Start, segment.Length);
        }
        output.Write(jpeg, scan, jpeg.Length - scan);
        return output.ToArray();
    }
}
