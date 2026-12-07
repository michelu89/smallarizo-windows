using System.Runtime.InteropServices.WindowsRuntime;
using Smallarizo.Core;
using Smallarizo.Shell;
using Smallarizo.Storage;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Smallarizo.App;

public static class Inbox
{
    public static string PastedName(DateTime now, string extension) =>
        L.T("Pasted image {0} at {1}", now.ToString("yyyy-MM-dd", Formatting.Culture), now.ToString("HH.mm.ss", Formatting.Culture)) + extension;

    public static async Task<List<string>> FromDataView(DataPackageView view, InboxArea inbox)
    {
        var paths = new List<string>();
        if (view.Contains(StandardDataFormats.StorageItems))
        {
            var items = await view.GetStorageItemsAsync();
            paths = await inbox.ImportAll(items.Select<IStorageItem, Func<Task<string?>>>(item => () => Copy(item, inbox)));
        }
        if (paths.Count == 0 && view.Contains(StandardDataFormats.Bitmap))
        {
            var reference = await view.GetBitmapAsync();
            using var stream = await reference.OpenReadAsync();
            var bytes = new byte[stream.Size];
            await stream.ReadAsync(bytes.AsBuffer(), (uint)bytes.Length, InputStreamOptions.None);
            if (await Task.Run(() => Save(bytes, inbox)) is string saved) paths.Add(saved);
        }
        return paths;
    }

    static async Task<string?> Copy(IStorageItem item, InboxArea inbox)
    {
        if (!string.IsNullOrEmpty(item.Path)) return item.Path;
        if (item is not StorageFile file) return null;
        return await inbox.CopyInto(async slot =>
        {
            var target = await StorageFolder.GetFolderFromPathAsync(slot);
            var copy = await file.CopyAsync(target, file.Name, NameCollisionOption.GenerateUniqueName);
            return copy.Path;
        });
    }

    public static bool HasContent(DragContent content) => content.VirtualFiles.Count > 0 || content.Png != null || content.Dib != null;

    public static Task<List<string>> FromDragContent(DragContent content, InboxArea inbox) => Task.Run(async () =>
    {
        var paths = await inbox.ImportAll(content.VirtualFiles.Select<VirtualFile, Func<Task<string?>>>(file => () => Task.FromResult(inbox.Import(file.Name, file.Data))));
        if (paths.Count > 0) return paths;
        var image = content.Png ?? (content.Dib is byte[] dib ? DataObjectReader.DibToBmp(dib) : null);
        if (image != null && Save(image, inbox) is string pasted) paths.Add(pasted);
        return paths;
    });

    public static string? Save(byte[] data, InboxArea inbox) => inbox.ImportImage(data, extension => PastedName(DateTime.Now, extension));
}
