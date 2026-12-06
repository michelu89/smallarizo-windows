namespace Smallarizo.Pdf;

public sealed record MergeResult(string Path, int PageCount, IReadOnlySet<MergeNote> Notes);
