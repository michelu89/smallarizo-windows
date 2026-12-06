using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Smallarizo.Imaging.Svg;

public static partial class SvgMinifier
{
    static readonly HashSet<string> EditorNamespaces =
    [
        "http://www.inkscape.org/namespaces/inkscape",
        "http://sodipodi.sourceforge.net/DTD/sodipodi-0.dtd",
        "http://ns.adobe.com/AdobeIllustrator/10.0/",
        "http://ns.adobe.com/Extensibility/1.0/",
        "http://ns.adobe.com/Graphs/1.0/",
        "http://ns.adobe.com/AdobeSVGViewerExtensions/3.0/",
        "http://ns.adobe.com/Variables/1.0/",
        "http://ns.adobe.com/SaveForWeb/1.0/",
        "http://ns.adobe.com/ImageReplacement/1.0/",
        "http://ns.adobe.com/GenericCustomNamespace/1.0/",
        "http://ns.adobe.com/XPath/1.0/",
        "http://www.bohemiancoding.com/sketch/ns",
        "http://www.figma.com/figma/ns",
    ];

    static readonly HashSet<string> EditorPrefixes = ["inkscape", "sodipodi", "i", "x", "graph", "sketch", "figma", "a"];

    static readonly HashSet<string> NumericAttributes =
    [
        "x", "y", "x1", "y1", "x2", "y2", "cx", "cy", "r", "rx", "ry", "width", "height", "fx", "fy", "stroke-width",
        "stroke-miterlimit", "stroke-dashoffset", "opacity", "fill-opacity", "stroke-opacity", "stop-opacity", "offset",
    ];

    static readonly HashSet<string> ListAttributes = ["d", "points", "viewBox"];
    static readonly HashSet<string> TextElements = ["text", "tspan", "textPath", "style", "script", "title", "desc"];

    [GeneratedRegex(@"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?")]
    private static partial Regex NumberPattern();

    public static byte[]? Minify(byte[] data)
    {
        var document = Load(data);
        var root = document?.DocumentElement;
        if (document == null || root == null || root.LocalName != "svg") return null;
        var decimals = Decimals(root);
        Clean(root, decimals);
        var output = root.OuterXml;
        var result = Encoding.UTF8.GetBytes(output);
        return Load(result) != null ? result : null;
    }

    static XmlDocument? Load(byte[] data)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = false };
        try
        {
            using var stream = new MemoryStream(data);
            using var reader = XmlReader.Create(stream, settings);
            var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
            document.Load(reader);
            return document;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    internal static int Decimals(XmlElement root)
    {
        var extent = 100.0;
        var viewBox = root.GetAttribute("viewBox");
        if (viewBox.Length > 0)
        {
            var values = Numbers(viewBox);
            if (values.Count == 4) extent = Math.Max(Math.Max(Math.Abs(values[2]), Math.Abs(values[3])), 1);
        }
        else if (root.GetAttribute("width") is { Length: > 0 } width && Numbers(width).FirstOrDefault() is var w && w > 0)
        {
            extent = Math.Max(w, 1);
        }
        return Math.Min(6, Math.Max(1, (int)Math.Ceiling(-Math.Log10(extent / 10_000))));
    }

    static void Clean(XmlElement element, int decimals)
    {
        foreach (var attribute in element.Attributes.Cast<XmlAttribute>().ToList())
        {
            var name = attribute.Name;
            if (attribute.Prefix == "xmlns" && (EditorNamespaces.Contains(attribute.Value) || attribute.Value.StartsWith("&ns_", StringComparison.Ordinal)))
            {
                element.Attributes.Remove(attribute);
            }
            else if (name.Contains(':') && attribute.Prefix != "xmlns" && EditorPrefixes.Contains(name.Split(':')[0]))
            {
                element.Attributes.Remove(attribute);
            }
            else if (NumericAttributes.Contains(name) || ListAttributes.Contains(name))
            {
                var value = attribute.Value;
                if (name == "d" && value.Any(c => c is 'a' or 'A')) continue;
                var relative = name == "d" && value.Any(c => "mlhvcsqt".Contains(c));
                attribute.Value = Shorten(value, relative ? Math.Min(decimals + 3, 6) : decimals);
            }
        }
        var keepsText = TextElements.Contains(element.LocalName);
        for (var child = element.LastChild; child != null;)
        {
            var previous = child.PreviousSibling;
            switch (child.NodeType)
            {
                case XmlNodeType.Comment:
                case XmlNodeType.ProcessingInstruction:
                    element.RemoveChild(child);
                    break;
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                case XmlNodeType.Text when !keepsText && string.IsNullOrWhiteSpace(child.Value):
                    if (!keepsText) element.RemoveChild(child);
                    break;
                case XmlNodeType.Element:
                    var childElement = (XmlElement)child;
                    if (IsEditorElement(childElement) || childElement.LocalName == "metadata") element.RemoveChild(child);
                    else Clean(childElement, decimals);
                    break;
            }
            child = previous;
        }
    }

    static bool IsEditorElement(XmlElement element) =>
        element.Name.Contains(':') && EditorPrefixes.Contains(element.Name.Split(':')[0]);

    internal static List<double> Numbers(string text) =>
        NumberPattern().Matches(text)
            .Select(m => double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? (double?)v : null)
            .Where(v => v.HasValue)
            .Select(v => v!.Value)
            .ToList();

    public static string Shorten(string text, int decimals)
    {
        var builder = new StringBuilder(text.Length);
        var last = 0;
        foreach (Match match in NumberPattern().Matches(text))
        {
            if (!double.TryParse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) continue;
            builder.Append(text, last, match.Index - last);
            builder.Append(Format(value, decimals));
            last = match.Index + match.Length;
        }
        builder.Append(text, last, text.Length - last);
        return string.Join(' ', builder.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    internal static string Format(double value, int decimals)
    {
        var factor = Math.Pow(10, decimals);
        var rounded = Math.Round(value * factor, MidpointRounding.AwayFromZero) / factor;
        if (rounded == 0) return "0";
        var text = rounded.ToString("F" + decimals, CultureInfo.InvariantCulture);
        if (text.Contains('.')) text = text.TrimEnd('0').TrimEnd('.');
        if (text.StartsWith("0.", StringComparison.Ordinal)) text = text[1..];
        if (text.StartsWith("-0.", StringComparison.Ordinal)) text = "-" + text[2..];
        return text;
    }
}
