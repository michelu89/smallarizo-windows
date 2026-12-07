using Smallarizo.Core;
using Smallarizo.Storage;

namespace Smallarizo.Sessions;

public sealed partial class Session
{
    long pendingSavings;

    sealed class SaveBatch
    {
        public bool FolderDeclined { get; set; }
    }

    static long SavedBytes(JobResult? result) => result is null ? 0 : Math.Max(0, result.OriginalBytes - result.OutputBytes);

    void Choose(Guid itemId, JobResult result, FileItem? replaced, SaveBatch batch, SavedCopy? keep = null)
    {
        pendingSavings += SavedBytes(result) - SavedBytes(replaced?.Result);
        var lineage = Item(itemId)?.Lineage ?? replaced?.Lineage ?? itemId;
        var goal = Item(itemId)?.Goal ?? replaced?.Goal ?? Goal.Auto;
        var previous = saveChain;
        saveChain = ChooseAfter(previous, itemId, lineage, goal, result, batch, keep);
    }

    SavedCopy? CurrentCopy(Guid lineage) => savedCopies.TryGetValue(lineage, out var current) ? current.Copy : null;

    void FlushSavings()
    {
        var delta = pendingSavings;
        pendingSavings = 0;
        if (delta != 0) settings.AddSavings(delta);
    }

    async Task ChooseAfter(Task previous, Guid itemId, Guid lineage, Goal goal, JobResult result, SaveBatch batch, SavedCopy? keep)
    {
        await previous;
        (SavedCopy Copy, long Bytes)? old = savedCopies.TryGetValue(lineage, out var current) ? current : null;
        SavedCopy? saved;
        if (keep == null)
        {
            saved = await Save(result, batch);
            if (saved != null && old is { } own && own.Copy.Path != saved.Path)
            {
                var fresh = saved;
                saved = await Task.Run(() => Replace(own.Copy, own.Bytes, fresh));
            }
        }
        else
        {
            saved = keep;
            if (old is { } own && own.Copy.Path != keep.Path) await Task.Run(() => DeleteOwnCopy(own.Copy.Path, own.Bytes));
        }
        if (saved != null)
        {
            savedCopies[lineage] = (saved, result.OutputBytes);
            Update(itemId, i => i.Saved = saved);
            Saved?.Invoke(saved.Path);
        }
        services.History.Add([HistoryEntry.From(result, goal, id: lineage, savedPath: saved?.Path)]);
    }

    static SavedCopy Replace(SavedCopy old, long oldBytes, SavedCopy saved)
    {
        if (!DeleteOwnCopy(old.Path, oldBytes)) return saved;
        var sameSlot = string.Equals(Path.GetDirectoryName(old.Path), Path.GetDirectoryName(saved.Path), StringComparison.OrdinalIgnoreCase)
            && string.Equals(Path.GetExtension(old.Path), Path.GetExtension(saved.Path), StringComparison.OrdinalIgnoreCase);
        if (!sameSlot || File.Exists(old.Path)) return saved;
        try
        {
            File.Move(saved.Path, old.Path);
            return saved with { Path = old.Path };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return saved;
        }
    }

    static bool DeleteOwnCopy(string path, long bytes)
    {
        try
        {
            if (!File.Exists(path)) return true;
            if (new FileInfo(path).Length != bytes) return false;
            File.Delete(path);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Write("old copy kept: " + exception.GetType().Name);
            return false;
        }
    }

    async Task<SavedCopy?> Save(JobResult result, SaveBatch batch)
    {
        if (settings.SaveMode == SaveMode.TemporaryOnly || result.PassThrough != null) return null;
        var password = Password(result.SourcePath);
        try
        {
            if (settings.SaveMode == SaveMode.ToFolder) return Copy(await SaveToOutputFolder(result, password, batch), SavePlace.Folder);
            if (services.IsTemporaryOriginal(result.SourcePath)) return Copy(await SaveBesideTemporary(result, password), SavePlace.Folder);
            return Copy(await SaveNextToOriginal(result, password), SavePlace.NextToOriginal);
        }
        catch (Exception exception) when (exception is SafeSaveException or IOException or UnauthorizedAccessException)
        {
            Log.Write("save failed: " + exception.GetType().Name);
            var name = Path.GetFileName(result.SourcePath);
            Tell(new SessionNotice(exception is SafeSaveException { Error: SafeSaveError.ResultInvalid } ? SessionNoticeKind.SaveDamaged : SessionNoticeKind.SaveFailed, name));
            return null;
        }
    }

    static SavedCopy? Copy(string? path, SavePlace place) => path == null ? null : new SavedCopy(path, place);

    async Task<string?> SaveToOutputFolder(JobResult result, string? password, SaveBatch batch)
    {
        if (batch.FolderDeclined) return null;
        var folder = await OutputFolder();
        if (folder == null)
        {
            batch.FolderDeclined = true;
            Tell(new SessionNotice(SessionNoticeKind.NoOutputFolder));
            return null;
        }
        return await Task.Run(() => services.SaveToFolder(result, password, folder));
    }

    async Task<string?> SaveBesideTemporary(JobResult result, string? password)
    {
        var folder = settings.OutputFolder;
        if (string.IsNullOrEmpty(folder) || !await Task.Run(() => Directory.Exists(folder))) return null;
        return await Task.Run(() => services.SaveToFolder(result, password, folder));
    }

    async Task<string?> OutputFolder()
    {
        var folder = settings.OutputFolder;
        if (!string.IsNullOrEmpty(folder) && await Task.Run(() => Directory.Exists(folder))) return folder;
        folder = await services.ChooseOutputFolder();
        if (folder != null) settings.OutputFolder = folder;
        return folder;
    }

    async Task<string?> SaveNextToOriginal(JobResult result, string? password)
    {
        var suffix = services.SaveSuffix();
        return await Task.Run(() => services.SaveNextToOriginal(result, password, suffix));
    }
}
