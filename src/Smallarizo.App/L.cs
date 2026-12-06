using Microsoft.Windows.ApplicationModel.Resources;
using Smallarizo.Core;

namespace Smallarizo.App;

public static class L
{
    static ResourceMap? map;
    static ResourceContext? context;

    public static string Language { get; private set; } = "en-US";

    public static bool IsGerman => Language.StartsWith("de", StringComparison.OrdinalIgnoreCase);

    public static void Initialize(string language)
    {
        Language = language;
        Formatting.Culture = Formatting.CultureFor(language);
        try
        {
            var manager = new ResourceManager();
            map = manager.MainResourceMap.TryGetSubtree("Resources");
            context = manager.CreateResourceContext();
            context.QualifierValues["Language"] = language;
        }
        catch (Exception exception)
        {
            Log.Write("resources unavailable: " + exception.GetType().Name);
            map = null;
        }
    }

    static string? Lookup(string key)
    {
        if (map == null || context == null) return null;
        try
        {
            return map.TryGetValue(key, context)?.ValueAsString;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static string T(string english, params object[] args)
    {
        var text = Lookup(StringKey.For(english)) ?? english;
        return Format(text, args);
    }

    public static string Plural(long count, string englishOther, params object[] args)
    {
        var key = StringKey.For(englishOther);
        var text = (count == 1 ? Lookup(key + StringKey.OneSuffix) : null) ?? Lookup(key) ?? englishOther;
        return Format(text, args);
    }

    static string Format(string text, object[] args) =>
        args.Length == 0 ? text.Replace("{{", "{").Replace("}}", "}") : string.Format(Formatting.Culture, text, args);
}
