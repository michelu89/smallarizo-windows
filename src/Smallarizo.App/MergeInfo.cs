using Smallarizo.Pdf;

namespace Smallarizo.App;

public sealed record MergeInfo(int PageCount, int SourceCount, IReadOnlySet<MergeNote> Notes, long? Target);
