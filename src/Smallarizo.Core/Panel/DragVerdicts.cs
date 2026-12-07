namespace Smallarizo.Core;

public static class DragVerdicts
{
    public static (DragVerdictKind Kind, List<string> Folders) Verdict(IReadOnlyList<string> paths, bool hasVirtualFiles, IReadOnlyList<string> virtualNames, bool hasImageData)
    {
        var folders = new List<string>();
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                folders.Add(path);
                continue;
            }
            if (ImageKindExtensions.FromPath(path) != null) return (DragVerdictKind.Show, folders);
        }
        if (hasVirtualFiles)
        {
            if (virtualNames.Count == 0 || virtualNames.Any(n => ImageKindExtensions.FromPath(n) != null)) return (DragVerdictKind.Show, folders);
        }
        if (paths.Count == 0 && !hasVirtualFiles && hasImageData) return (DragVerdictKind.Show, folders);
        return folders.Count == 0 ? (DragVerdictKind.Hide, folders) : (DragVerdictKind.CheckFolders, folders);
    }

    public static bool FolderContainsSupported(IEnumerable<string> folders, int limit = 2000)
    {
        var visited = 0;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        foreach (var folder in folders)
        {
            IEnumerable<string> entries;
            try
            {
                entries = Directory.EnumerateFileSystemEntries(folder, "*", options);
            }
            catch
            {
                continue;
            }
            foreach (var entry in entries)
            {
                visited++;
                if (visited > limit) return false;
                if (ImageKindExtensions.FromPath(entry) != null && File.Exists(entry)) return true;
            }
        }
        return false;
    }
}
