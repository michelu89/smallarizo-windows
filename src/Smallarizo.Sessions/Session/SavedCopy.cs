namespace Smallarizo.Sessions;

public enum SavePlace
{
    NextToOriginal,
    Folder,
}

public sealed record SavedCopy(string Path, SavePlace Place);
