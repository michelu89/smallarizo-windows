namespace Smallarizo.Storage;

public sealed class SafeSaveException(SafeSaveError error) : Exception(error.ToString())
{
    public SafeSaveError Error { get; } = error;
}
