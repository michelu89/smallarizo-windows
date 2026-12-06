namespace Smallarizo.Storage;

public static class AppFolders
{
    public static string Temp => Path.Combine(Path.GetTempPath(), "Smallarizo");

    public static string Results => Path.Combine(Temp, "Results");

    public static string Data => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Smallarizo");
}
