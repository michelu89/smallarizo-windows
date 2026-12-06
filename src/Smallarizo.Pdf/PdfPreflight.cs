using Smallarizo.Core;

namespace Smallarizo.Pdf;

public sealed record PdfPreflight(int PageCount, bool IsEncrypted, bool IsSigned, bool IsPdfA, bool HasForm)
{
    public static PdfPreflight Inspect(string path, string? password)
    {
        int pages;
        bool encrypted;
        using (var session = QpdfSession.Open(path, password))
        {
            pages = session.PageCount;
            encrypted = session.IsEncrypted;
        }
        var found = RawScan(path, "/ByteRange"u8.ToArray(), "/Sig"u8.ToArray(), "pdfaid:part"u8.ToArray(), "/AcroForm"u8.ToArray());
        return new PdfPreflight(pages, encrypted, found[0] && found[1], found[2], found[3]);
    }

    public static bool IsReadable(string path)
    {
        try
        {
            using var session = QpdfSession.Open(path, null);
            return session.PageCount > 0;
        }
        catch (CompressionException exception)
        {
            return exception.Error is CompressionError.PasswordRequired or CompressionError.WrongPassword;
        }
    }

    public static bool ContainsSignature(byte[] data)
    {
        var span = data.AsSpan();
        return span.IndexOf("/ByteRange"u8) >= 0 && span.IndexOf("/Sig"u8) >= 0;
    }

    internal static bool[] RawScan(string path, params byte[][] patterns)
    {
        var found = new bool[patterns.Length];
        var overlap = patterns.Max(p => p.Length) - 1;
        var buffer = new byte[(1 << 20) + overlap];
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
            var carried = 0;
            while (true)
            {
                var read = stream.Read(buffer, carried, buffer.Length - carried);
                if (read <= 0) break;
                var window = buffer.AsSpan(0, carried + read);
                for (var i = 0; i < patterns.Length; i++)
                {
                    if (!found[i] && window.IndexOf(patterns[i]) >= 0) found[i] = true;
                }
                if (found.All(f => f)) break;
                carried = Math.Min(overlap, window.Length);
                window[^carried..].CopyTo(buffer);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
        return found;
    }
}
