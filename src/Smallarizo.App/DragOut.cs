using Microsoft.UI.Xaml;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace Smallarizo.App;

public static class DragOut
{
    public static void Enable(UIElement element, Func<IReadOnlyList<string>> paths, Action? started = null, Action<bool>? ended = null)
    {
        element.CanDrag = true;
        element.DragStarting += async (_, e) =>
        {
            var list = paths();
            if (list.Count == 0)
            {
                e.Cancel = true;
                return;
            }
            var deferral = e.GetDeferral();
            try
            {
                var files = new List<IStorageItem>();
                foreach (var path in list) files.Add(await StorageFile.GetFileFromPathAsync(path));
                e.Data.SetStorageItems(files, true);
                e.Data.RequestedOperation = DataPackageOperation.Copy;
                e.AllowedOperations = DataPackageOperation.Copy;
                started?.Invoke();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                e.Cancel = true;
            }
            finally
            {
                deferral.Complete();
            }
        };
        if (ended != null) element.DropCompleted += (_, e) => ended(e.DropResult != DataPackageOperation.None);
    }
}
