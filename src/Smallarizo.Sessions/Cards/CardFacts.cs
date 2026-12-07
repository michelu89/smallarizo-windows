using Smallarizo.Core;
using Smallarizo.Pdf;

namespace Smallarizo.Sessions;

public sealed record CardFacts(ItemOffers Offers, MergeInfo? Merge, ResultDescription? Description, bool PdfANote, IReadOnlyList<MergeNote> MergeNotes,
    SavedCopy? Saved, bool OffersCodecStore)
{
    public static CardFacts For(FileItem item, ItemOffers offers, MergeInfo? merge, bool showsDescription)
    {
        var result = item.Result;
        var target = merge != null || showsDescription ? offers.Target : null;
        var description = result == null ? null : ResultDescription.Describe([result], target);
        var notes = merge?.Notes.OrderBy(n => n.ToString(), StringComparer.Ordinal).ToList() ?? [];
        return new CardFacts(offers, merge, description, result?.Notes.Contains(ResultNote.PdfA) == true, notes, result == null ? null : item.Saved,
            item.State.Status == JobStatus.Failed && item.State.Error == CompressionError.CodecMissing);
    }
}
