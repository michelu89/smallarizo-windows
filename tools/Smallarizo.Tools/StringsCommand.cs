using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Smallarizo.Core;

namespace Smallarizo.Tools;

static partial class StringsCommand
{
    static readonly string[] Catalogs =
    [
        Path.Combine("App", "Resources", "Localizable.xcstrings"),
        Path.Combine("Packages", "SmallarizoKit", "Sources", "DropKit", "Resources", "Localizable.xcstrings"),
    ];

    sealed record Entry(string English, string? EnglishOne, string? German, string? GermanOne);

    public static int Run(string macRepo, string overlayPath, string outDir)
    {
        var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var catalog in Catalogs)
        {
            var path = Path.Combine(macRepo, catalog);
            if (!File.Exists(path))
            {
                Console.Error.WriteLine($"missing catalog: {path}");
                return 1;
            }
            foreach (var entry in ReadCatalog(path)) entries[entry.English] = entry;
        }
        if (File.Exists(overlayPath))
        {
            using var overlay = JsonDocument.Parse(File.ReadAllBytes(overlayPath));
            foreach (var property in overlay.RootElement.EnumerateObject())
            {
                var value = property.Value;
                if (value.ValueKind == JsonValueKind.String)
                {
                    entries[property.Name] = new Entry(property.Name, null, value.GetString(), null);
                }
                else
                {
                    entries[property.Name] = new Entry(
                        property.Name, Optional(value, "enOne"), Optional(value, "de"), Optional(value, "deOne"));
                }
            }
        }
        var english = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var german = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in entries.Values)
        {
            var key = StringKey.For(entry.English);
            english[key] = entry.English;
            if (entry.EnglishOne != null) english[key + StringKey.OneSuffix] = entry.EnglishOne;
            if (entry.German != null) german[key] = entry.German;
            if (entry.GermanOne != null) german[key + StringKey.OneSuffix] = entry.GermanOne;
        }
        WriteResw(Path.Combine(outDir, "en-US", "Resources.resw"), english);
        WriteResw(Path.Combine(outDir, "de-DE", "Resources.resw"), german);
        Console.WriteLine($"{english.Count} English and {german.Count} German strings written");
        return 0;
    }

    static string? Optional(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    static IEnumerable<Entry> ReadCatalog(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        foreach (var item in document.RootElement.GetProperty("strings").EnumerateObject())
        {
            if (item.Name.Contains("${", StringComparison.Ordinal)) continue;
            if (item.Value.TryGetProperty("shouldTranslate", out var translate) && translate.ValueKind == JsonValueKind.False) continue;
            var localizations = item.Value.TryGetProperty("localizations", out var l) ? l : default;
            var (en, enOne) = Read(localizations, "en");
            var (de, deOne) = Read(localizations, "de");
            var source = Convert(en ?? item.Name);
            yield return new Entry(source, enOne == null ? null : Convert(enOne), de == null ? null : Convert(de), deOne == null ? null : Convert(deOne));
        }
    }

    static (string? Other, string? One) Read(JsonElement localizations, string language)
    {
        if (localizations.ValueKind != JsonValueKind.Object || !localizations.TryGetProperty(language, out var localization)) return (null, null);
        if (localization.TryGetProperty("stringUnit", out var unit)) return (Unit(unit), null);
        if (localization.TryGetProperty("variations", out var variations) && variations.TryGetProperty("plural", out var plural))
        {
            string? other = plural.TryGetProperty("other", out var o) && o.TryGetProperty("stringUnit", out var ou) ? Unit(ou) : null;
            string? one = plural.TryGetProperty("one", out var n) && n.TryGetProperty("stringUnit", out var nu) ? Unit(nu) : null;
            return (other, one);
        }
        return (null, null);
    }

    static string? Unit(JsonElement unit)
    {
        var state = unit.TryGetProperty("state", out var s) ? s.GetString() : null;
        if (state is not ("translated" or null)) return null;
        var value = unit.GetProperty("value").GetString();
        return value is null or "None" ? null : value;
    }

    public static string Convert(string text)
    {
        var builder = new StringBuilder();
        var next = 0;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '{' || c == '}')
            {
                builder.Append(c).Append(c);
                i++;
                continue;
            }
            if (c != '%')
            {
                builder.Append(c);
                i++;
                continue;
            }
            if (i + 1 < text.Length && text[i + 1] == '%')
            {
                builder.Append('%');
                i += 2;
                continue;
            }
            var match = Specifier().Match(text, i);
            if (!match.Success || match.Index != i)
            {
                builder.Append(c);
                i++;
                continue;
            }
            var index = match.Groups[1].Success ? int.Parse(match.Groups[1].Value) - 1 : next++;
            builder.Append('{').Append(index).Append('}');
            i += match.Length;
        }
        return builder.ToString();
    }

    [GeneratedRegex(@"%(?:(\d+)\$)?(?:@|ll[du]|l[du]|[du]|\.?\d*f)")]
    private static partial Regex Specifier();

    static void WriteResw(string path, SortedDictionary<string, string> values)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var builder = new StringBuilder();
        builder.Append("""
            <?xml version="1.0" encoding="utf-8"?>
            <root>
              <resheader name="resmimetype">
                <value>text/microsoft-resx</value>
              </resheader>
              <resheader name="version">
                <value>2.0</value>
              </resheader>
              <resheader name="reader">
                <value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>
              </resheader>
              <resheader name="writer">
                <value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>
              </resheader>

            """);
        foreach (var (key, value) in values)
        {
            builder.Append($"  <data name=\"{key}\" xml:space=\"preserve\">\n    <value>{SecurityElement.Escape(value)}</value>\n  </data>\n");
        }
        builder.Append("</root>\n");
        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(true));
    }
}
