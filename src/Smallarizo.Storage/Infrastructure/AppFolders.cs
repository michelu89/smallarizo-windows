using Smallarizo.Core;

namespace Smallarizo.Storage;

public static class AppFolders
{
    public static string Temp => TempAreas.Root;

    public static string Results => TempAreas.Results;

    public static string Data => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Smallarizo");
}
