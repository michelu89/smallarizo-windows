namespace Smallarizo.Storage;

public static class DiskSpace
{
    public static long? AvailableBytes(string? path = null)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path ?? Path.GetTempPath()));
            return root == null ? null : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static bool HasRoom(long batchBytes, string? path = null) =>
        AvailableBytes(path) is not { } available || available > (long)(batchBytes * 1.2) + 200_000_000;
}
