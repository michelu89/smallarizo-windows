namespace Smallarizo.Core.Tests;

public class ResultVerdictTests
{
    sealed class OriginalBytes : IPassThrough
    {
        public Task<CompressionOutput> Keep(Job job, PassThroughReason reason, IReadOnlySet<ResultNote>? notes = null) =>
            Task.FromResult(new CompressionOutput(new byte[job.OriginalBytes], job.Kind, reason, notes: notes));
    }

    static Job Job(long original, long? budget = null) => new()
    {
        SourcePath = "a.pdf",
        Kind = ImageKind.Pdf,
        OriginalBytes = original,
        PixelCount = 0,
        Goal = budget == null ? Goal.Auto : Goal.Portal2MB,
        ByteBudget = budget,
    };

    static CompressionOutput Output(long bytes, QualityAlternative? alternative = null) =>
        new(new byte[bytes], ImageKind.Pdf, level: QualityLevel.NoVisibleDifference, alternative: alternative);

    [Fact]
    public async Task NotSmallerKeepsTheOriginal()
    {
        var judged = await ResultVerdict.Judge(Job(1000), Output(1000), new OriginalBytes());

        Assert.Equal(PassThroughReason.AlreadyOptimal, judged.PassThrough);
        Assert.False(judged.MissedTarget);
    }

    [Fact]
    public async Task UnreachableTargetStaysMissedAfterKeepingTheOriginal()
    {
        var judged = await ResultVerdict.Judge(Job(3000, budget: 2000), Output(3100), new OriginalBytes());

        Assert.True(judged.IsPassThrough);
        Assert.True(judged.MissedTarget);
    }

    [Fact]
    public async Task OverBudgetResultIsMissed()
    {
        var judged = await ResultVerdict.Judge(Job(3000, budget: 2000), Output(2500), new OriginalBytes());

        Assert.False(judged.IsPassThrough);
        Assert.True(judged.MissedTarget);
    }

    [Theory]
    [InlineData(800, true)]
    [InlineData(500, false)]
    [InlineData(1000, false)]
    public async Task AlternativeMustSitBetweenResultAndOriginal(long alternativeBytes, bool kept)
    {
        var alternative = new QualityAlternative(new byte[alternativeBytes], ImageKind.Pdf, QualityLevel.NoVisibleDifference);

        var judged = await ResultVerdict.Judge(Job(1000), Output(500, alternative), new OriginalBytes());

        Assert.Equal(kept, judged.Alternative != null);
    }
}
