namespace Smallarizo.Storage;

public static class AppLog
{
    static readonly Lock gate = new();
    const long MaxBytes = 1_000_000;

    public static string FilePath => Path.Combine(AppFolders.Data, "Logs", "Smallarizo.log");

    public static void Write(string message)
    {
        try
        {
            lock (gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > MaxBytes) File.Move(FilePath, FilePath + ".1", true);
                File.AppendAllText(FilePath, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
