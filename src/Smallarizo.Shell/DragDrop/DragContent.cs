using Smallarizo.Core;

namespace Smallarizo.Shell;

public sealed record DragContent(
    IReadOnlyList<string> Paths, bool HasVirtualFiles, IReadOnlyList<string> VirtualNames, bool HasImageData, byte[]? Png, byte[]? Dib)
{
    public IReadOnlyList<VirtualFile> VirtualFiles { get; init; } = [];

    public IEnumerable<ImageKind> Kinds =>
        Paths.Select(ImageKindExtensions.FromPath).Concat(VirtualNames.Select(ImageKindExtensions.FromPath)).OfType<ImageKind>();

    public bool IsSupported()
    {
        var (kind, folders) = DragVerdicts.Verdict(Paths, HasVirtualFiles, VirtualNames, HasImageData);
        return kind switch
        {
            DragVerdictKind.Show => true,
            DragVerdictKind.CheckFolders => DragVerdicts.FolderContainsSupported(folders),
            _ => false,
        };
    }
}
