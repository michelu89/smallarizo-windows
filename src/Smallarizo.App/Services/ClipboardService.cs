using Smallarizo.Storage;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace Smallarizo.App;

public static class ClipboardService
{
    public static async Task<List<string>> ReadAsync(InboxArea inbox)
    {
        try
        {
            return await Inbox.FromDataView(Clipboard.GetContent(), inbox);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Write("clipboard read failed: " + exception.GetType().Name);
            return [];
        }
    }

    public static async Task CopyFilesAsync(IReadOnlyList<string> paths)
    {
        try
        {
            var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
            var files = new List<IStorageItem>();
            foreach (var path in paths) files.Add(await StorageFile.GetFileFromPathAsync(path));
            package.SetStorageItems(files);
            Clipboard.SetContent(package);
            Clipboard.Flush();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Write("copy failed: " + exception.GetType().Name);
        }
    }
}
