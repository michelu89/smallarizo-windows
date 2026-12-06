using System.Xml;
using Smallarizo.Core;
using Smallarizo.Imaging;
using Smallarizo.Pdf;

namespace Smallarizo.Storage;

public static class ResultVerifier
{
    public static bool IsValid(string candidate, ImageKind kind, string result, string source, string? password = null)
    {
        long size;
        try
        {
            size = new FileInfo(candidate).Length;
            if (size <= 0 || size != new FileInfo(result).Length) return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        return kind switch
        {
            ImageKind.Pdf => IsValidPdf(candidate, source, password),
            ImageKind.Svg => IsValidSvg(candidate),
            _ => IsValidImage(candidate, result, kind),
        };
    }

    static bool IsValidImage(string candidate, string result, ImageKind kind)
    {
        try
        {
            var opened = ImageCodec.Open(candidate, kind);
            var reference = ImageCodec.Open(result, kind);
            if (opened.Width <= 0 || opened.Height <= 0 || opened.Width != reference.Width || opened.Height != reference.Height) return false;
            var preview = ImageCodec.Decode(opened, 64, false).Image;
            return preview.Width > 0;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return false;
        }
    }

    static bool IsValidPdf(string candidate, string source, string? password)
    {
        PdfPreflight document;
        try
        {
            document = PdfPreflight.Inspect(candidate, password);
        }
        catch (CompressionException)
        {
            return false;
        }
        if (document.PageCount <= 0) return false;
        try
        {
            var original = PdfPreflight.Inspect(source, password);
            return original.PageCount <= 0 || original.PageCount == document.PageCount;
        }
        catch (CompressionException)
        {
            return true;
        }
    }

    static bool IsValidSvg(string candidate)
    {
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = XmlReader.Create(candidate, settings);
            if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "svg") return false;
            while (reader.Read())
            {
            }
            return true;
        }
        catch (Exception exception) when (exception is XmlException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
