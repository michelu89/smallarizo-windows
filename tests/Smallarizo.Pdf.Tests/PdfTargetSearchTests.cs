namespace Smallarizo.Pdf.Tests;

public sealed class PdfTargetSearchTests
{
    static int Size(double dpi, double quality) => (int)(dpi * dpi * quality / 10);

    static PdfOptimizer Fake(List<(double Dpi, double Quality)> tried) => (dpi, quality, progress) =>
    {
        tried.Add((dpi, quality));
        progress(0.5);
        progress(1);
        return Task.FromResult(new byte[Size(dpi, quality)]);
    };

    [Fact]
    public async Task StopsAtTheFirstStepThatFits()
    {
        var tried = new List<(double, double)>();
        var result = await PdfTargetSearch.Run(1_000, (150, 0.75), Fake(tried), _ => { }, CancellationToken.None);

        Assert.False(result.Missed);
        Assert.True(result.Data.Length <= 1_000);
        Assert.Equal((150.0, 0.75), tried[0]);
        Assert.True(tried.Count <= PdfTargetSearch.MaxTries(PdfTargetSearch.Steps((150, 0.75)).Count));
        Assert.Contains((result.Dpi, result.Quality), tried);
        Assert.Equal(Size(150, 0.75), result.Best!.Length);
    }

    [Fact]
    public async Task AnUnreachableBudgetReturnsTheSmallestAndSaysSo()
    {
        var tried = new List<(double, double)>();
        var result = await PdfTargetSearch.Run(1, (150, 0.75), Fake(tried), _ => { }, CancellationToken.None);

        Assert.True(result.Missed);
        Assert.Equal(2, tried.Count);
        Assert.Equal((50.0, 0.4), (result.Dpi, result.Quality));
    }

    [Fact]
    public async Task ProgressNeverGoesBackwards()
    {
        var reported = new List<double>();
        await PdfTargetSearch.Run(1, (150, 0.75), Fake([]), reported.Add, CancellationToken.None);

        Assert.Equal(reported.Order(), reported);
        Assert.Equal(1, reported[^1], 3);
    }

    [Fact]
    public void SizeGoalsStartFromTheAutomaticSettings()
    {
        var automatic = PdfEngine.Settings(Goal.Auto);
        foreach (var goal in new[] { Goal.Email5MB, Goal.Portal2MB, Goal.CustomSize }) Assert.Equal(automatic, PdfEngine.Settings(goal));
    }

    [Fact]
    public async Task TheLargestStepThatFitsIsFoundWithFewTries()
    {
        var steps = PdfTargetSearch.Steps((150, 0.75));
        var tried = new List<(double, double)>();
        var budget = Size(steps[7].Dpi, steps[7].Quality);

        var result = await PdfTargetSearch.Run(budget, (150, 0.75), Fake(tried), _ => { }, CancellationToken.None);

        Assert.Equal(steps[7], (result.Dpi, result.Quality));
        Assert.True(tried.Count < steps.Count / 2);
    }
}
