using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Smallarizo.Imaging.Tests;

namespace Smallarizo.Pdf.Tests;

static partial class TestPdfs
{
    static readonly byte[] Padding =
    [
        0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08,
        0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A,
    ];

    const int Permissions = -4;

    public static string Write(string path, int pages = 2, int imagePixels = 2400, string? userPassword = null, string? ownerPassword = null,
        bool duplicateImage = false)
    {
        var photo = TestImages.Photo(imagePixels, imagePixels * 2 / 3, noise: 20);
        var rgb = photo.ToRgb();
        var image = Deflate(rgb);
        var objects = new List<(string Dictionary, byte[]? Stream)>
        {
            ("<< /Type /Catalog /Pages 2 0 R >>", null),
            ("", null),
            ("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>", null),
        };
        var kids = new List<int>();
        for (var page = 0; page < pages; page++)
        {
            var content = new StringBuilder();
            for (var line = 0; line < 20; line++)
            {
                content.Append($"BT /F1 12 Tf 50 {790 - line * 16} Td (Seite {page + 1}, Zeile {line + 1}: Smallarizo verkleinert nur Bilder, nie den Text.) Tj ET\n");
            }
            content.Append("q 360 0 0 240 117 120 cm /Im0 Do Q\n");
            if (duplicateImage) content.Append("q 120 0 0 80 117 380 cm /Im1 Do Q\n");
            var imageDictionary = $"<< /Type /XObject /Subtype /Image /Width {photo.Width} /Height {photo.Height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode";
            objects.Add((imageDictionary, image));
            var first = objects.Count;
            var second = first;
            if (duplicateImage)
            {
                objects.Add((imageDictionary, image));
                second = objects.Count;
            }
            objects.Add(("<< /Filter /FlateDecode", Deflate(Encoding.ASCII.GetBytes(content.ToString()))));
            var contents = objects.Count;
            var xobjects = duplicateImage ? $"/Im0 {first} 0 R /Im1 {second} 0 R" : $"/Im0 {first} 0 R";
            objects.Add(($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents {contents} 0 R /Resources << /Font << /F1 3 0 R >> /XObject << {xobjects} >> >> >>", null));
            kids.Add(objects.Count);
        }
        objects[1] = ($"<< /Type /Pages /Kids [{string.Join(' ', kids.Select(k => $"{k} 0 R"))}] /Count {pages} >>", null);
        var id = RandomNumberGenerator.GetBytes(16);
        byte[]? key = null;
        string? encrypt = null;
        if (userPassword != null)
        {
            var owner = OwnerEntry(ownerPassword ?? userPassword, userPassword);
            key = FileKey(userPassword, owner, id);
            var user = UserEntry(key, id);
            encrypt = $"<< /Filter /Standard /V 2 /R 3 /Length 128 /O <{Convert.ToHexString(owner)}> /U <{Convert.ToHexString(user)}> /P {Permissions} >>";
        }
        using var output = new MemoryStream();
        void Text(string s) => output.Write(Encoding.Latin1.GetBytes(s));
        Text("%PDF-1.7\n%âãÏÓ\n");
        var offsets = new List<long>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(output.Position);
            var number = i + 1;
            var (dictionary, stream) = objects[i];
            Text($"{number} 0 obj\n");
            if (stream == null)
            {
                Text(dictionary + "\nendobj\n");
                continue;
            }
            var body = key != null ? Rc4(ObjectKey(key, number), stream) : stream;
            Text($"{dictionary} /Length {body.Length} >>\nstream\n");
            output.Write(body);
            Text("\nendstream\nendobj\n");
        }
        var encryptNumber = 0;
        if (encrypt != null)
        {
            offsets.Add(output.Position);
            encryptNumber = objects.Count + 1;
            Text($"{encryptNumber} 0 obj\n{encrypt}\nendobj\n");
        }
        var xref = output.Position;
        Text($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) Text($"{offset:D10} 00000 n \n");
        var hex = Convert.ToHexString(id);
        var trailerEncrypt = encrypt != null ? $" /Encrypt {encryptNumber} 0 R" : "";
        Text($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R /ID [<{hex}> <{hex}>]{trailerEncrypt} >>\nstartxref\n{xref}\n%%EOF\n");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, output.ToArray());
        return path;
    }

    public static string WriteSigned(string path)
    {
        string[] bodies =
        [
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] /SigFlags 3 >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Annots [4 0 R] >>",
            "<< /FT /Sig /T (Unterschrift) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /P 3 0 R /V 5 0 R >>",
            "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 10 20 10] /Contents <00> >>",
        ];
        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (var i = 0; i < bodies.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{i + 1} 0 obj\n{bodies[i]}\nendobj\n");
        }
        var xref = pdf.Length;
        pdf.Append($"xref\n0 {bodies.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {bodies.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        File.WriteAllText(path, pdf.ToString(), Encoding.ASCII);
        return path;
    }

    static byte[] Pad(string password)
    {
        var bytes = Encoding.Latin1.GetBytes(password);
        var padded = new byte[32];
        var count = Math.Min(32, bytes.Length);
        Array.Copy(bytes, padded, count);
        Array.Copy(Padding, 0, padded, count, 32 - count);
        return padded;
    }

    static byte[] OwnerEntry(string owner, string user)
    {
        var hash = MD5.HashData(Pad(owner));
        for (var i = 0; i < 50; i++) hash = MD5.HashData(hash);
        var result = Rc4(hash, Pad(user));
        for (var i = 1; i <= 19; i++) result = Rc4(hash.Select(b => (byte)(b ^ i)).ToArray(), result);
        return result;
    }

    static byte[] FileKey(string user, byte[] owner, byte[] id)
    {
        var input = new List<byte>();
        input.AddRange(Pad(user));
        input.AddRange(owner);
        input.AddRange(BitConverter.GetBytes(Permissions));
        input.AddRange(id);
        var hash = MD5.HashData(input.ToArray());
        for (var i = 0; i < 50; i++) hash = MD5.HashData(hash);
        return hash;
    }

    static byte[] UserEntry(byte[] key, byte[] id)
    {
        var hash = MD5.HashData([.. Padding, .. id]);
        var result = Rc4(key, hash);
        for (var i = 1; i <= 19; i++) result = Rc4(key.Select(b => (byte)(b ^ i)).ToArray(), result);
        return [.. result, .. new byte[16]];
    }

    static byte[] ObjectKey(byte[] key, int number) =>
        MD5.HashData([.. key, (byte)number, (byte)(number >> 8), (byte)(number >> 16), 0, 0]);

    static byte[] Rc4(byte[] key, byte[] data)
    {
        var s = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        for (int i = 0, j = 0; i < 256; i++)
        {
            j = (j + s[i] + key[i % key.Length]) & 255;
            (s[i], s[j]) = (s[j], s[i]);
        }
        var output = new byte[data.Length];
        for (int n = 0, i = 0, j = 0; n < data.Length; n++)
        {
            i = (i + 1) & 255;
            j = (j + s[i]) & 255;
            (s[i], s[j]) = (s[j], s[i]);
            output[n] = (byte)(data[n] ^ s[(s[i] + s[j]) & 255]);
        }
        return output;
    }

    static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var z = new ZLibStream(output, CompressionLevel.Fastest, true)) z.Write(data);
        return output.ToArray();
    }

    [GeneratedRegex(@"stream\r?\n")]
    private static partial Regex StreamStart();

    [GeneratedRegex(@"\(((?:[^()\\]|\\.)*)\)\s*Tj")]
    private static partial Regex ShownText();

    public static List<string> TextLines(byte[] pdf) =>
        Inflated(pdf).SelectMany(content => ShownText().Matches(content).Select(m => m.Groups[1].Value)).Where(line => line.StartsWith("Seite ", StringComparison.Ordinal)).ToList();

    public static string Everything(byte[] pdf) => Encoding.Latin1.GetString(pdf) + string.Concat(Inflated(pdf));

    static List<string> Inflated(byte[] pdf)
    {
        var lines = new List<string>();
        var text = Encoding.Latin1.GetString(pdf);
        foreach (Match match in StreamStart().Matches(text))
        {
            var start = match.Index + match.Length;
            var end = text.IndexOf("endstream", start, StringComparison.Ordinal);
            if (end < 0) continue;
            try
            {
                using var input = new MemoryStream(pdf, start, end - start);
                using var z = new ZLibStream(input, CompressionMode.Decompress);
                using var reader = new StreamReader(z, Encoding.Latin1);
                lines.Add(reader.ReadToEnd());
            }
            catch (InvalidDataException)
            {
            }
        }
        return lines;
    }
}
