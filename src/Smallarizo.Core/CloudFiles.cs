namespace Smallarizo.Core;

public static class CloudFiles
{
    const FileAttributes RecallOnOpen = (FileAttributes)0x40000;
    const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;

    public static bool NeedsDownload(FileAttributes attributes) =>
        (attributes & (RecallOnOpen | RecallOnDataAccess | FileAttributes.Offline)) != 0;

    public static bool NeedsDownload(string path)
    {
        try
        {
            return NeedsDownload(File.GetAttributes(path));
        }
        catch
        {
            return false;
        }
    }

    public static async Task EnsureLocalAsync(string path, TimeSpan? timeout = null, CancellationToken cancellation = default)
    {
        if (!NeedsDownload(path) && File.Exists(path)) return;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(timeout ?? TimeSpan.FromMinutes(5));
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var buffer = new byte[1 << 20];
            while (await stream.ReadAsync(buffer, limit.Token).ConfigureAwait(false) > 0)
            {
            }
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new IOException("download timed out");
        }
    }
}
