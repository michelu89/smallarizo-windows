namespace Smallarizo.Core;

public sealed class IntakeResult
{
    public List<IntakeItem> Items { get; } = [];
    public int SkippedUnsupported { get; set; }
    public List<string> SkippedNames { get; } = [];
    public int DuplicatesDropped { get; set; }

    internal void Skip(string path)
    {
        SkippedUnsupported++;
        SkippedNames.Add(Path.GetFileName(path.TrimEnd('\\', '/')));
    }
}
