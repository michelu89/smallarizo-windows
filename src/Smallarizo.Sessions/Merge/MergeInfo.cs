using Smallarizo.Pdf;

namespace Smallarizo.Sessions;

public sealed record MergeInfo(int PageCount, int SourceCount, IReadOnlySet<MergeNote> Notes, long? Target);
