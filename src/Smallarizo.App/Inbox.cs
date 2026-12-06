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

    public static async Task<List<string>> FromDataView(DataPackageView view, string folder)
    {
        var paths = new List<string>();
        if (view.Contains(StandardDataFormats.StorageItems))
        {
            var items = await view.GetStorageItemsAsync();
            foreach (var item in items)
            {
                if (!string.IsNullOrEmpty(item.Path))
                {
                    paths.Add(item.Path);
                }
                else if (item is StorageFile file)
                {
                    Directory.CreateDirectory(folder);
                    var target = await StorageFolder.GetFolderFromPathAsync(folder);
                    var copy = await file.CopyAsync(target, file.Name, NameCollisionOption.GenerateUniqueName);
                    paths.Add(copy.Path);
                }
            }
        }
        if (paths.Count == 0 && view.Contains(StandardDataFormats.Bitmap))
        {
            var reference = await view.GetBitmapAsync();
            using var stream = await reference.OpenReadAsync();
            var bytes = new byte[stream.Size];
            await stream.ReadAsync(bytes.AsBuffer(), (uint)bytes.Length, InputStreamOptions.None);
            if (Save(bytes, folder) is string saved) paths.Add(saved);
        }
        return paths;
    }

    public static List<string> FromDragContent(DragContent content, string folder)
    {
        var paths = new List<string>();
        foreach (var file in content.VirtualFiles)
        {
            if (SaveNamed(file.Name, file.Data, folder) is string saved) paths.Add(saved);
        }
        if (paths.Count > 0) return paths;
        var image = content.Png ?? (content.Dib is byte[] dib ? DataObjectReader.DibToBmp(dib) : null);
        if (image != null && Save(image, folder) is string pasted) paths.Add(pasted);
        return paths;
    }

    static string? SaveNamed(string name, byte[] data, string folder)
    {
        var fileName = Path.GetFileName(name);
        foreach (var invalid in Path.GetInvalidFileNameChars()) fileName = fileName.Replace(invalid, '_');
        if (string.IsNullOrWhiteSpace(fileName) || ImageKindExtensions.FromPath(fileName) == null) return null;
        Directory.CreateDirectory(folder);
        var path = OriginalWriter.UniquePath(folder, fileName);
        File.WriteAllBytes(path, data);
        return path;
    }

    public static string? Save(byte[] data, string folder)
    {
        var kind = ImageKindExtensions.Sniff(data);
        if (kind == null) return null;
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, PastedName(DateTime.Now, "." + kind.Value.PreferredExtension()));
        File.WriteAllBytes(path, data);
        return path;
    }
}
