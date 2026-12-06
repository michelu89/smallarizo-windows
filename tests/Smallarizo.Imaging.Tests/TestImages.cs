using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Smallarizo.Imaging.Metadata;

namespace Smallarizo.Imaging.Tests;

static class TestImages
{
    struct Noise(ulong state)
    {
        ulong state = state;

        public byte Next()
        {
            state ^= state << 13;
            state ^= state >> 7;
            state ^= state << 17;
            return (byte)(state >> 24);
        }
    }

    public static RgbaImage Photo(int width, int height, bool alpha = false, int noise = 24, ulong seed = 0x9E3779B97F4A7C15)
    {
        var pixels = new byte[width * height * 4];
        var rng = new Noise(seed);
        var chroma = Math.Max(1, noise / 4);
        for (var y = 0; y < height; y++)
        {
            var fy = (double)y / Math.Max(height - 1, 1);
            for (var x = 0; x < width; x++)
            {
                var fx = (double)x / Math.Max(width - 1, 1);
                var wave = (Math.Sin(fx * 9.0) * Math.Cos(fy * 7.0) + 1) / 2;
                var grain = rng.Next() % (2 * noise + 1) - noise;
                byte Jitter(double b, ref Noise r)
                {
                    var n = r.Next() % (2 * chroma + 1) - chroma;
                    return (byte)Math.Clamp((int)(b * 255) + grain + n, 0, 255);
                }
                var i = (y * width + x) * 4;
                var a = alpha ? Math.Clamp(1.2 - Math.Sqrt((fx - 0.5) * (fx - 0.5) + (fy - 0.5) * (fy - 0.5)) * 2, 0, 1) : 1;
                var r = Jitter(0.2 + 0.6 * fx, ref rng);
                var g = Jitter(0.3 + 0.5 * wave, ref rng);
                var b = Jitter(0.8 - 0.6 * fy, ref rng);
                var alphaByte = (byte)(a * 255);
                pixels[i] = alphaByte == 0 ? (byte)0 : r;
                pixels[i + 1] = alphaByte == 0 ? (byte)0 : g;
                pixels[i + 2] = alphaByte == 0 ? (byte)0 : b;
                pixels[i + 3] = alphaByte;
            }
        }
        return new RgbaImage(width, height, pixels);
    }

    public static RgbaImage Graphic(int width, int height, bool alpha = false)
    {
        var canvas = new Canvas(width, height, alpha ? (byte)0 : (byte)255, alpha ? (byte)0 : (byte)255, alpha ? (byte)0 : (byte)255,
            alpha ? (byte)0 : (byte)255);
        canvas.Fill(0, 0, width, 60, 38, 102, 217);
        for (var row = 0; row < 6; row++) canvas.Fill(40, height - (40 + row * 70) - 40, width / 2, 40, 235, 235, 240);
        for (var row = 0; row < 8; row++)
        {
            canvas.Text($"Testzeile {row}: Smallarizo komprimiert lokal.", width / 2 + 20, height - (60 + row * 50) - 28, 28, 26, 26, 26);
        }
        return canvas.Image;
    }

    public static RgbaImage UiScreenshot(int width = 2880, int height = 1800, bool photoInset = false)
    {
        var canvas = new Canvas(width, height, 237, 240, 245, 255);
        for (var y = 0; y < 104; y++)
        {
            var t = y / 103.0;
            var v = (byte)(247 - t * 17);
            canvas.Fill(0, y, width, 1, v, v, (byte)(v + 2));
        }
        byte[][] lights = [[255, 94, 87], [255, 189, 46], [41, 201, 64]];
        for (var i = 0; i < 3; i++) canvas.Ellipse(36 + i * 44, 42, 28, 28, lights[i][0], lights[i][1], lights[i][2]);
        canvas.Fill(0, 104, 520, height - 104, 219, 224, 235);
        canvas.RoundedFill(24, 196, 472, 64, 14, 51, 122, 245);
        string[] words = ["Projekt", "Bericht", "Entwurf", "Bilder", "Rechnung", "Notizen", "Termine", "Archiv", "Kunden", "Vorlage"];
        for (var row = 0; row < (height - 330) / 70; row++)
        {
            canvas.Text($"{words[row % words.Length]} {row + 1}", 60, 320 + row * 70 - 30, 30, 38, 38, 38);
        }
        canvas.Fill(560, 144, width - 600, height - 184, 255, 255, 255);
        var top = 220;
        var line = 0;
        while (top < height - 120)
        {
            var text = string.Join(' ', Enumerable.Range(0, 12).Select(k => words[(k * 7 + line) % words.Length].ToLowerInvariant()));
            var blue = line % 9 == 0;
            canvas.Text(text, 620, top - 26, 26, blue ? (byte)26 : (byte)51, blue ? (byte)77 : (byte)51, blue ? (byte)204 : (byte)51);
            if (line % 6 == 5)
            {
                canvas.RoundedFill(width - 420, top - 44, 300, 56, 12, 51, 122, 245);
                canvas.Text("Speichern", width - 340, top - 30, 26, 255, 255, 255);
            }
            top += 46;
            line++;
        }
        canvas.Grain(0, 104, 520, height - 104);
        canvas.Grain(0, 0, width, 104);
        if (photoInset) canvas.Draw(Photo(900, 600), width - 1060, height - 160 - 600);
        return canvas.Image;
    }

    public static byte[] GpsExif(int orientation = 1) => ExifCodec.Write(
        [Ascii(0x010F, "TestCam"), Ascii(0x0110, "Synthetic 1"), Short(Tags.Orientation, (ushort)orientation)],
        [Ascii(Tags.BodySerialNumber, "SN-1234567890"), Ascii(Tags.LensSerialNumber, "LENS-42"), Ascii(0x9003, "2026:11:13 12:00:00")],
        [Ascii(1, "N"), Rationals(2, 48, 8, 13.75), Ascii(3, "E"), Rationals(4, 11, 34, 34.05), Rationals(6, 519)]);

    public static byte[] OrientationExif(int orientation) => ExifCodec.Write([Short(Tags.Orientation, (ushort)orientation)], [], null);

    public static byte[] ScreenshotExif() => ExifCodec.Write([], [Comment("Screenshot")], null);

    public static ExifEntry Ascii(ushort tag, string value)
    {
        var bytes = Encoding.ASCII.GetBytes(value + "\0");
        return new ExifEntry(tag, 2, (uint)bytes.Length, bytes);
    }

    public static ExifEntry Short(ushort tag, ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        return new ExifEntry(tag, 3, 1, bytes);
    }

    static ExifEntry Comment(string text)
    {
        var bytes = Encoding.ASCII.GetBytes("ASCII\0\0\0" + text);
        return new ExifEntry(Tags.UserComment, 7, (uint)bytes.Length, bytes);
    }

    static ExifEntry Rationals(ushort tag, params double[] values)
    {
        var bytes = new byte[values.Length * 8];
        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 8), (uint)Math.Round(values[i] * 100));
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 8 + 4), 100);
        }
        return new ExifEntry(tag, 5, (uint)values.Length, bytes);
    }

    public static string Folder(string name)
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SmallarizoTests", name, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    public static string WriteJpeg(string path, RgbaImage image, double quality = 1.0, byte[]? exif = null)
    {
        File.WriteAllBytes(path, ImageCodec.Encode(image, ImageKind.Jpeg, quality, new EncodeMetadata(exif, null, null, null)));
        return path;
    }

    public static string WritePng(string path, RgbaImage image, double? dpi = null, byte[]? exif = null)
    {
        File.WriteAllBytes(path, PngWriter.Encode(image, null, dpi, exif));
        return path;
    }

    public static string Write(string path, RgbaImage image, ImageKind kind, double quality = 1.0)
    {
        File.WriteAllBytes(path, ImageCodec.Encode(image, kind, quality, EncodeMetadata.None));
        return path;
    }

    public static string WriteRetinaScreenshot(string path, RgbaImage image) => WritePng(path, image, 144, ScreenshotExif());

    public static string WriteSixteenBitPng(string path, RgbaImage image)
    {
        using var raw = new MemoryStream();
        for (var y = 0; y < image.Height; y++)
        {
            raw.WriteByte(0);
            for (var x = 0; x < image.Width; x++)
            {
                for (var c = 0; c < 3; c++)
                {
                    var v = image.Pixels[(y * image.Width + x) * 4 + c];
                    raw.WriteByte(v);
                    raw.WriteByte(v);
                }
            }
        }
        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)image.Width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)image.Height);
        header[8] = 16;
        header[9] = 2;
        WritePngFile(path, header, [("IDAT", Deflate(raw.ToArray()))]);
        return path;
    }

    public static string WriteAnimatedPng(string path)
    {
        var a = Photo(120, 80);
        var b = Graphic(120, 80);
        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, 120);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), 80);
        header[8] = 8;
        header[9] = 6;
        var actl = new byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(actl, 2);
        byte[] Frame(uint sequence)
        {
            var f = new byte[26];
            BinaryPrimitives.WriteUInt32BigEndian(f, sequence);
            BinaryPrimitives.WriteUInt32BigEndian(f.AsSpan(4), 120);
            BinaryPrimitives.WriteUInt32BigEndian(f.AsSpan(8), 80);
            BinaryPrimitives.WriteUInt16BigEndian(f.AsSpan(20), 1);
            BinaryPrimitives.WriteUInt16BigEndian(f.AsSpan(22), 2);
            return f;
        }
        var second = Deflate(Filtered(b));
        var fdat = new byte[4 + second.Length];
        BinaryPrimitives.WriteUInt32BigEndian(fdat, 2);
        second.CopyTo(fdat, 4);
        WritePngFile(path, header, [("acTL", actl), ("fcTL", Frame(0)), ("IDAT", Deflate(Filtered(a))), ("fcTL", Frame(1)), ("fdAT", fdat)]);
        return path;
    }

    static byte[] Filtered(RgbaImage image)
    {
        var raw = new byte[(image.Stride + 1) * image.Height];
        for (var y = 0; y < image.Height; y++) Buffer.BlockCopy(image.Pixels, y * image.Stride, raw, y * (image.Stride + 1) + 1, image.Stride);
        return raw;
    }

    static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var z = new ZLibStream(output, CompressionLevel.Optimal, true)) z.Write(data);
        return output.ToArray();
    }

    static void WritePngFile(string path, byte[] header, (string Type, byte[] Body)[] chunks)
    {
        using var output = new MemoryStream();
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        PngFile.WriteChunk(output, "IHDR", header);
        foreach (var (type, body) in chunks) PngFile.WriteChunk(output, type, body);
        PngFile.WriteChunk(output, "IEND", []);
        File.WriteAllBytes(path, output.ToArray());
    }

    public static IntakeItem Intake(string path) => new FileIntake(new ImageProbe()).Inspect(path) ?? throw new InvalidOperationException(path);

    public static Job JobFor(string path, Goal goal, long? target = null, OutputPreference preference = OutputPreference.Automatic) =>
        Job.Batch([Intake(path)], goal, target, preference)[0];

    public static Task<CompressionOutput> Compress(string path, Goal goal, long? target = null,
        OutputPreference preference = OutputPreference.Automatic, ImageEngine? engine = null) =>
        (engine ?? new ImageEngine()).CompressAsync(JobFor(path, goal, target, preference), _ => { }, (_, _) => { }, CancellationToken.None);

    public static RgbaImage Decode(byte[] data) => ImageCodec.DecodeBytes(data) ?? throw new InvalidOperationException("undecodable");

    public static double Ssim(RgbaImage a, RgbaImage b)
    {
        var reference = QualityGuard.Reference(a.Pixels, a.Width, a.Height, a.Stride);
        return QualityGuard.Ssim(reference, b.Pixels, b.Width, b.Height, b.Stride);
    }

    public static RgbaImage Crop(RgbaImage image, int x, int y, int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var row = 0; row < height; row++) Buffer.BlockCopy(image.Pixels, ((y + row) * image.Width + x) * 4, pixels, row * width * 4, width * 4);
        return new RgbaImage(width, height, pixels);
    }
}

sealed class Canvas
{
    public RgbaImage Image { get; }
    readonly byte[] p;

    public Canvas(int width, int height, byte r, byte g, byte b, byte a)
    {
        Image = RgbaImage.Blank(width, height, r, g, b, a);
        p = Image.Pixels;
    }

    void Set(int x, int y, byte r, byte g, byte b)
    {
        if (x < 0 || y < 0 || x >= Image.Width || y >= Image.Height) return;
        var i = (y * Image.Width + x) * 4;
        p[i] = r;
        p[i + 1] = g;
        p[i + 2] = b;
        p[i + 3] = 255;
    }

    public void Fill(int x, int y, int width, int height, byte r, byte g, byte b)
    {
        for (var yy = Math.Max(0, y); yy < Math.Min(Image.Height, y + height); yy++)
        {
            for (var xx = Math.Max(0, x); xx < Math.Min(Image.Width, x + width); xx++) Set(xx, yy, r, g, b);
        }
    }

    public void Ellipse(int x, int y, int width, int height, byte r, byte g, byte b)
    {
        double cx = x + width / 2.0, cy = y + height / 2.0, rx = width / 2.0, ry = height / 2.0;
        for (var yy = y; yy < y + height; yy++)
        {
            for (var xx = x; xx < x + width; xx++)
            {
                var dx = (xx + 0.5 - cx) / rx;
                var dy = (yy + 0.5 - cy) / ry;
                if (dx * dx + dy * dy <= 1) Set(xx, yy, r, g, b);
            }
        }
    }

    public void RoundedFill(int x, int y, int width, int height, int radius, byte r, byte g, byte b)
    {
        for (var yy = y; yy < y + height; yy++)
        {
            for (var xx = x; xx < x + width; xx++)
            {
                var dx = Math.Max(Math.Max(x + radius - xx, xx - (x + width - 1 - radius)), 0);
                var dy = Math.Max(Math.Max(y + radius - yy, yy - (y + height - 1 - radius)), 0);
                if (dx * dx + dy * dy <= radius * radius) Set(xx, yy, r, g, b);
            }
        }
    }

    public void Text(string text, int x, int y, int size, byte r, byte g, byte b)
    {
        var advance = (int)(size * 0.6);
        var stroke = Math.Max(2, size / 9);
        var glyphHeight = (int)(size * 0.72);
        foreach (var c in text)
        {
            if (c != ' ')
            {
                var code = c * 2654435761u;
                var w = advance - stroke;
                var tall = char.IsUpper(c) || char.IsDigit(c) || "bdfhklt".Contains(c);
                var top = tall ? y : y + glyphHeight / 3;
                var h = y + glyphHeight - top;
                Fill(x, top, stroke, h, r, g, b);
                if ((code & 1) != 0) Fill(x + w - stroke, top, stroke, h, r, g, b);
                if ((code & 2) != 0) Fill(x, top, w, stroke, r, g, b);
                if ((code & 4) != 0) Fill(x, top + h / 2 - stroke / 2, w, stroke, r, g, b);
                if ((code & 8) != 0 || (code & 7) == 0) Fill(x, top + h - stroke, w, stroke, r, g, b);
            }
            x += advance;
        }
    }

    public void Grain(int x, int y, int width, int height)
    {
        ulong state = 0xA5A55A5A12345678;
        for (var yy = y; yy < Math.Min(Image.Height, y + height); yy++)
        {
            for (var xx = x; xx < Math.Min(Image.Width, x + width); xx++)
            {
                state ^= state << 13;
                state ^= state >> 7;
                state ^= state << 17;
                var delta = (int)((byte)(state >> 24) % 3) - 1;
                var i = (yy * Image.Width + xx) * 4;
                for (var c = 0; c < 3; c++) p[i + c] = (byte)Math.Clamp(p[i + c] + delta, 0, 255);
            }
        }
    }

    public void Draw(RgbaImage image, int x, int y)
    {
        for (var row = 0; row < image.Height; row++)
        {
            if (y + row < 0 || y + row >= Image.Height) continue;
            var width = Math.Min(image.Width, Image.Width - x);
            Buffer.BlockCopy(image.Pixels, row * image.Stride, p, ((y + row) * Image.Width + x) * 4, width * 4);
        }
    }
}
