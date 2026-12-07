using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace Smallarizo.App;

public static class ShareService
{
    static readonly Dictionary<nint, DataTransferManager> managers = [];
    static List<string> pending = [];
    static Action? completed;

    public static bool Show(nint hwnd, IReadOnlyList<string> paths, Action onCompleted)
    {
        if (hwnd == 0) return false;
        try
        {
            if (!managers.ContainsKey(hwnd))
            {
                var manager = DataTransferManagerInterop.GetForWindow(hwnd);
                manager.DataRequested += OnDataRequested;
                manager.TargetApplicationChosen += (_, _) => App.Dispatcher?.TryEnqueue(() => completed?.Invoke());
                managers[hwnd] = manager;
            }
            pending = paths.ToList();
            completed = onCompleted;
            DataTransferManagerInterop.ShowShareUIForWindow(hwnd);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Write("share failed: " + exception.GetType().Name);
            return false;
        }
    }

    static async void OnDataRequested(DataTransferManager sender, DataRequestedEventArgs args)
    {
        var deferral = args.Request.GetDeferral();
        try
        {
            var files = new List<IStorageItem>();
            foreach (var path in pending) files.Add(await StorageFile.GetFileFromPathAsync(path));
            args.Request.Data.Properties.Title = pending.Count == 1 ? Path.GetFileName(pending[0]) : "Smallarizo";
            args.Request.Data.SetStorageItems(files);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Write("share data failed: " + exception.GetType().Name);
        }
        finally
        {
            deferral.Complete();
        }
    }
}
