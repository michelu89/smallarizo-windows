namespace Smallarizo.Core;

public static class GoalOptions
{
    const int Enough = 200;

    public static bool OnlyAutomatic(IEnumerable<string> paths)
    {
        var kinds = paths.SelectMany(Files).Take(Enough).Select(ImageKindExtensions.FromPath).OfType<ImageKind>().ToList();
        return kinds.Count > 0 && kinds.All(k => k == ImageKind.Svg);
    }

    static IEnumerable<string> Files(string path)
    {
        try
        {
            return Directory.Exists(path)
                ? Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true }).Take(Enough).ToList()
                : [path];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
