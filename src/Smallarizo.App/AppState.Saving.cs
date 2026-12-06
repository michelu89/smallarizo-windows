using Smallarizo.Core;
using Smallarizo.Storage;

namespace Smallarizo.App;

public sealed partial class AppState
{
    public async Task ApplySaveMode(JobResult result, Guid itemId)
    {
        if (Settings.SaveMode == SaveMode.TemporaryOnly || result.PassThrough != null) return;
        var password = SessionPasswords.GetValueOrDefault(result.SourcePath);
        try
        {
            var saved = Settings.SaveMode == SaveMode.ToFolder
                ? await SaveToOutputFolder(result, password)
                : await SaveNextToOriginal(result, password);
            if (saved == null) return;
            Update(itemId, i => i.SavedPath = saved);
            ScreenshotWatcher?.NoteOwnOutput(saved);
        }
        catch (Exception exception) when (exception is SafeSaveException or IOException or UnauthorizedAccessException)
        {
            Log.Write("save failed: " + exception.GetType().Name);
            var name = Path.GetFileName(result.SourcePath);
            ShowNotice(exception is SafeSaveException { Error: SafeSaveError.ResultInvalid }
                ? L.T("The result for “{0}” was damaged and was not saved.", name)
                : L.T("The result for “{0}” could not be saved.", name));
        }
    }

    async Task<string?> SaveToOutputFolder(JobResult result, string? password)
    {
        var folder = await OutputFolder();
        if (folder == null)
        {
            ShowNotice(L.T("No destination folder chosen – the result is ready to drag out only."));
            return null;
        }
        return await Task.Run(() => OriginalWriter.SaveToFolder(result.OutputPath, folder, result.SourcePath, result.OutputKind, password));
    }

    async Task<string?> OutputFolder()
    {
        var folder = Settings.OutputFolder;
        if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) return folder;
        folder = await FilePickers.ChooseFolder(OwnerWindow);
        if (folder != null) Settings.OutputFolder = folder;
        return folder;
    }

    static async Task<string?> SaveNextToOriginal(JobResult result, string? password)
    {
        var suffix = OriginalWriter.Suffix(L.Language);
        return await Task.Run(() => OriginalWriter.SaveNextToOriginal(result.OutputPath, result.SourcePath, result.OutputKind, password, suffix));
    }
}
