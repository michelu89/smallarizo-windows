using Microsoft.UI;
using Smallarizo.Core;

namespace Smallarizo.App;

public static class FilePickers
{
    static WindowId Owner(nint hwnd) => Win32Interop.GetWindowIdFromWindow(hwnd != 0 ? hwnd : App.OwnerHandle);

    public static async Task<List<string>> ChooseFiles(nint hwnd)
    {
        try
        {
            var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(Owner(hwnd));
            foreach (var extension in ImageKindExtensions.SupportedExtensions) picker.FileTypeFilter.Add("." + extension.TrimStart('.'));
            var results = await picker.PickMultipleFilesAsync();
            return results?.Select(r => r.Path).Where(p => !string.IsNullOrEmpty(p)).ToList() ?? [];
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Write("file picker failed: " + exception.GetType().Name);
            return [];
        }
    }

    public static async Task<List<string>> ChooseFolders(nint hwnd)
    {
        try
        {
            var picker = new Microsoft.Windows.Storage.Pickers.FolderPicker(Owner(hwnd));
            var results = await picker.PickMultipleFoldersAsync();
            return results?.Select(r => r.Path).Where(p => !string.IsNullOrEmpty(p)).ToList() ?? [];
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Write("folder picker failed: " + exception.GetType().Name);
            return [];
        }
    }

    public static async Task<string?> ChooseFolder(nint hwnd)
    {
        try
        {
            var picker = new Microsoft.Windows.Storage.Pickers.FolderPicker(Owner(hwnd));
            var result = await picker.PickSingleFolderAsync();
            return string.IsNullOrEmpty(result?.Path) ? null : result.Path;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Write("folder picker failed: " + exception.GetType().Name);
            return null;
        }
    }
}
