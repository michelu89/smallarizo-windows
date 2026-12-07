using Smallarizo.Core;

namespace Smallarizo.Storage;

public static class OriginalWriter
{
    public static readonly string[] KnownSuffixes = Formatting.KnownSuffixes;
    const string StagePrefix = ".smallarizo-";
    const string ZoneStream = ":Zone.Identifier";

    public static string Suffix(string? language) =>
        language != null && language.StartsWith("de", StringComparison.OrdinalIgnoreCase) ? "-klein" : "-small";

    public static string CurrentSuffix => Suffix(System.Globalization.CultureInfo.CurrentUICulture.Name);

    public static string SiblingPath(string source, ImageKind kind, string? suffix = null) =>
        UniquePath(Path.GetDirectoryName(Path.GetFullPath(source))!, ResultStore.FileName(source, kind), suffix ?? CurrentSuffix);

    public static string UniquePath(string folder, string fileName, string suffix = "")
    {
        var name = Path.GetFileNameWithoutExtension(fileName) + suffix;
        var extension = Path.GetExtension(fileName);
        var candidate = Path.Combine(folder, name + extension);
        for (var counter = 2; File.Exists(candidate) || Directory.Exists(candidate); counter++)
        {
            candidate = Path.Combine(folder, $"{name} {counter}{extension}");
        }
        return candidate;
    }

    public static string SaveNextToOriginal(string result, string source, ImageKind kind, string? password = null, string? suffix = null)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(source))!;
        return Save(result, folder, kind, source, password, () => SiblingPath(source, kind, suffix));
    }

    public static string SaveToFolder(string result, string folder, string source, ImageKind kind, string? password = null) =>
        Save(result, folder, kind, source, password, () => UniquePath(folder, ResultStore.FileName(source, kind)));

    static string Save(string result, string folder, ImageKind kind, string source, string? password, Func<string> destination)
    {
        var staged = Stage(result, folder, kind, source, password);
        try
        {
            var sourceFull = Path.GetFullPath(source);
            for (var attempt = 0; attempt < 5; attempt++)
            {
                var target = destination();
                if (string.Equals(Path.GetFullPath(target), sourceFull, StringComparison.OrdinalIgnoreCase))
                {
                    throw new SafeSaveException(SafeSaveError.WriteFailed);
                }
                try
                {
                    File.Move(staged, target, false);
                }
                catch (IOException) when (File.Exists(target))
                {
                    continue;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    throw new SafeSaveException(SafeSaveError.WriteFailed);
                }
                Reveal(target);
                return target;
            }
            throw new SafeSaveException(SafeSaveError.WriteFailed);
        }
        finally
        {
            TryDelete(staged);
        }
    }

    static void Reveal(string path)
    {
        try
        {
            File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.Hidden);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLog.Write("saved copy stays hidden: " + exception.Message);
        }
    }

    static string Stage(string result, string folder, ImageKind kind, string source, string? password)
    {
        var staged = Path.Combine(folder, StagePrefix + Guid.NewGuid() + Path.GetExtension(result));
        try
        {
            File.Copy(result, staged, false);
            File.SetAttributes(staged, File.GetAttributes(staged) | FileAttributes.Hidden);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDelete(staged);
            throw new SafeSaveException(SafeSaveError.WriteFailed);
        }
        if (!ResultVerifier.IsValid(staged, kind, result, source, password))
        {
            TryDelete(staged);
            throw new SafeSaveException(SafeSaveError.ResultInvalid);
        }
        CopyZoneIdentifier(source, staged);
        return staged;
    }

    public static void CopyZoneIdentifier(string source, string target)
    {
        try
        {
            var zone = source + ZoneStream;
            if (!File.Exists(zone)) return;
            File.WriteAllBytes(target + ZoneStream, File.ReadAllBytes(zone));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
        }
    }

    static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
