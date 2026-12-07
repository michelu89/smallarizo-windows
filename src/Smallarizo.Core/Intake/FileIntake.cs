namespace Smallarizo.Core;

public sealed class FileIntake(IMediaProbe probe)
{
    public IntakeResult Resolve(IEnumerable<string> paths, CancellationToken token = default)
    {
        var result = new IntakeResult();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths) Visit(path, true, result, seen, token);
        return result;
    }

    void Visit(string path, bool isTopLevel, IntakeResult result, HashSet<string> seen, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(path);
        }
        catch
        {
            result.Skip(path);
            return;
        }
        var name = Path.GetFileName(path.TrimEnd('\\', '/'));
        var hidden = (attributes & FileAttributes.Hidden) != 0 || name.StartsWith('.');
        if (hidden && !isTopLevel) return;
        if ((attributes & FileAttributes.Directory) != 0)
        {
            if (!isTopLevel && (attributes & FileAttributes.ReparsePoint) != 0) return;
            string[] children;
            try
            {
                children = Directory.GetFileSystemEntries(path);
            }
            catch
            {
                children = [];
            }
            Array.Sort(children, NaturalComparer.Instance);
            foreach (var child in children) Visit(child, false, result, seen, token);
            return;
        }
        if ((attributes & FileAttributes.Device) != 0) return;

        string key;
        try
        {
            key = System.IO.Path.GetFullPath(path);
        }
        catch
        {
            key = path;
        }
        if (!seen.Add(key))
        {
            result.DuplicatesDropped++;
            return;
        }
        if (CloudFiles.NeedsDownload(attributes))
        {
            var kind = ImageKindExtensions.FromPath(path);
            if (kind is null)
            {
                result.Skip(path);
                return;
            }
            result.Items.Add(new IntakeItem(path, kind.Value, SafeLength(path), 0, NeedsDownload: true));
            return;
        }
        var item = Inspect(path);
        if (item is null)
        {
            result.Skip(path);
            return;
        }
        result.Items.Add(item);
    }

    static long SafeLength(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch
        {
            return 0;
        }
    }

    public IntakeItem? Inspect(string path)
    {
        var byteCount = SafeLength(path);
        var head = ReadHead(path);
        var declared = ImageKindExtensions.FromPath(path) ?? (head is null ? null : ImageKindExtensions.Sniff(head));
        if (declared is null) return null;
        if (declared == ImageKind.Pdf)
        {
            return new IntakeItem(path, ImageKind.Pdf, byteCount, 0, probe.IsReadablePdf(path));
        }
        if (declared == ImageKind.Svg)
        {
            return new IntakeItem(path, ImageKind.Svg, byteCount, 0);
        }
        var damaged = new IntakeItem(path, declared.Value, byteCount, 0, false);
        if (head is null || head.Length == 0) return damaged;
        var sniffed = ImageKindExtensions.Sniff(head);
        if (sniffed is null) return damaged;
        if (sniffed == ImageKind.Pdf) return new IntakeItem(path, ImageKind.Pdf, byteCount, 0, probe.IsReadablePdf(path));
        if (sniffed == ImageKind.Svg) return new IntakeItem(path, ImageKind.Svg, byteCount, 0);
        var probed = probe.ProbeImage(path, sniffed.Value);
        if (!probed.Readable || probed.Width <= 0 || probed.Height <= 0)
        {
            return new IntakeItem(path, sniffed.Value, byteCount, 0, false);
        }
        return new IntakeItem(path, sniffed.Value, byteCount, (long)probed.Width * probed.Height);
    }

    static byte[]? ReadHead(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.None);
            var buffer = new byte[512];
            var read = stream.ReadAtLeast(buffer, buffer.Length, false);
            return buffer[..read];
        }
        catch
        {
            return null;
        }
    }
}
