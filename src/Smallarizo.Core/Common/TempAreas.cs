namespace Smallarizo.Core;

public static class TempAreas
{
    public static string Root => Path.Combine(Path.GetTempPath(), "Smallarizo");

    public static string Results => Path.Combine(Root, "Results");

    public static string Inbox => Path.Combine(Root, "Inbox");

    public static string Work => Path.Combine(Root, "work");

    public static bool IsTemporary(string path, string? root = null)
    {
        var area = Path.GetFullPath(root ?? Root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(area, StringComparison.OrdinalIgnoreCase);
    }
}
