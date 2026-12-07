using Smallarizo.Pdf;

namespace Smallarizo.Sessions.Tests;

public sealed class CardFactsTests
{
    static FileItem Finished(bool missed = false, bool pdfA = false)
    {
        var result = new JobResult
        {
            JobId = Guid.NewGuid(),
            SourcePath = "C:/x/a.pdf",
            OutputPath = "C:/y/a.pdf",
            OutputKind = ImageKind.Pdf,
            SourceKind = ImageKind.Pdf,
            OriginalBytes = 4_000_000,
            OutputBytes = 3_000_000,
            MissedTarget = missed,
            Notes = pdfA ? new HashSet<ResultNote> { ResultNote.PdfA } : new HashSet<ResultNote>(),
        };
        return new FileItem(result.JobId, result.SourcePath, Goal.Auto)
        {
            State = JobState.Finished(result),
            Saved = new SavedCopy("C:/out/a.pdf", SavePlace.Folder),
        };
    }

    static readonly ItemOffers WithTarget = ItemOffers.None with { Target = 2_000_000 };

    [Fact]
    public void TheTargetIsDescribedOnlyWhenAsked()
    {
        var item = Finished(missed: true);

        Assert.Equal(ResultDescriptionKind.TargetMissed, CardFacts.For(item, WithTarget, null, true).Description!.Value.Kind);
        Assert.NotEqual(ResultDescriptionKind.TargetMissed, CardFacts.For(item, WithTarget, null, false).Description?.Kind);
    }

    [Fact]
    public void AMergedItemShowsItsPagesNotesAndTarget()
    {
        var merge = new MergeInfo(5, 3, new HashSet<MergeNote> { MergeNote.SignatureInvalidated, MergeNote.BookmarksDropped }, 2_000_000);

        var facts = CardFacts.For(Finished(missed: true, pdfA: true), WithTarget, merge, false);

        Assert.Same(merge, facts.Merge);
        Assert.Equal(ResultDescriptionKind.TargetMissed, facts.Description!.Value.Kind);
        Assert.True(facts.PdfANote);
        Assert.Equal([MergeNote.BookmarksDropped, MergeNote.SignatureInvalidated], facts.MergeNotes);
        Assert.Equal(SavePlace.Folder, facts.Saved!.Place);
    }

    [Fact]
    public void AMissingCodecOffersTheStore()
    {
        var item = new FileItem(Guid.NewGuid(), "C:/x/a.heic", Goal.Auto) { State = JobState.Failed(CompressionError.CodecMissing) };

        var facts = CardFacts.For(item, ItemOffers.None, null, false);

        Assert.True(facts.OffersCodecStore);
        Assert.Null(facts.Description);
        Assert.Null(facts.Saved);
    }
}
