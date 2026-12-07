namespace Smallarizo.Core.Tests;

public class FormatPolicyTests
{
    sealed class FixedCodecs(params ImageKind[] encodable) : ICodecCapabilities
    {
        public bool CanEncode(ImageKind kind) => encodable.Contains(kind);
    }

    static readonly FormatPolicy AllCodecs = new(new FixedCodecs(ImageKind.Jpeg, ImageKind.Png, ImageKind.Webp, ImageKind.Bmp, ImageKind.Gif, ImageKind.Tiff));

    static JobResult Result(ImageKind source, ImageKind output, PassThroughReason? passThrough = null) => new()
    {
        JobId = Guid.NewGuid(),
        SourcePath = "a",
        OutputPath = "b",
        SourceKind = source,
        OutputKind = output,
        OriginalBytes = 100,
        OutputBytes = 50,
        PassThrough = passThrough,
    };

    [Theory]
    [InlineData(Goal.Auto, true)]
    [InlineData(Goal.Smallest, true)]
    [InlineData(Goal.Email5MB, false)]
    [InlineData(Goal.Portal2MB, false)]
    public void WebpIsOnlyTriedWhereItCanBeTheResult(Goal goal, bool expected)
    {
        Assert.Equal(expected, AllCodecs.TriesWebp(goal, OutputPreference.Webp));
        Assert.False(AllCodecs.TriesWebp(goal, OutputPreference.Automatic));
        Assert.False(new FormatPolicy(new FixedCodecs(ImageKind.Jpeg)).TriesWebp(goal, OutputPreference.Webp));
    }

    [Theory]
    [InlineData(ImageKind.Bmp)]
    [InlineData(ImageKind.Gif)]
    public void BmpAndGifAreNeverReencodedAsThemselves(ImageKind kind)
    {
        Assert.True(AllCodecs.KeepsOriginal(kind, new OutputPlan(kind, false, false)));
    }

    [Fact]
    public void KeepsOriginalWhenThePlannedFormatCannotBeEncoded()
    {
        var policy = new FormatPolicy(new FixedCodecs(ImageKind.Jpeg));
        Assert.True(policy.KeepsOriginal(ImageKind.Png, new OutputPlan(ImageKind.Png, true, false)));
        Assert.False(policy.KeepsOriginal(ImageKind.Png, new OutputPlan(ImageKind.Jpeg, false, false)));
    }

    [Fact]
    public void WebpPreferenceFallsBackWhenWebpCannotBeEncoded()
    {
        var policy = new FormatPolicy(new FixedCodecs(ImageKind.Jpeg, ImageKind.Png));
        var plan = policy.Plan(ImageKind.Jpeg, Goal.Auto, new ImageTraits(false, ContentClass.PhotoLike), OutputPreference.Webp);
        Assert.Equal(ImageKind.Jpeg, plan.Kind);
    }

    [Fact]
    public void ConvertedRasterCanGoBackToItsOriginalFormat()
    {
        Assert.True(AllCodecs.CanKeepOriginalFormat(Result(ImageKind.Tiff, ImageKind.Jpeg)));
    }

    [Theory]
    [InlineData(ImageKind.Jpeg, ImageKind.Jpeg)]
    [InlineData(ImageKind.Bmp, ImageKind.Png)]
    [InlineData(ImageKind.Pdf, ImageKind.Jpeg)]
    public void CannotKeepOriginalFormat(ImageKind source, ImageKind output)
    {
        Assert.False(AllCodecs.CanKeepOriginalFormat(Result(source, output)));
    }

    [Fact]
    public void PassedThroughResultsCannotKeepOriginalFormat()
    {
        Assert.False(AllCodecs.CanKeepOriginalFormat(Result(ImageKind.Tiff, ImageKind.Jpeg, PassThroughReason.AlreadyOptimal)));
    }

    [Theory]
    [InlineData(ImageKind.Tiff, true)]
    [InlineData(ImageKind.Gif, true)]
    [InlineData(ImageKind.Jpeg, false)]
    [InlineData(ImageKind.Png, false)]
    public void DragHintsAgreeWithTheRouter(ImageKind kind, bool converted)
    {
        var (hint, _) = DragHints.For([kind], OutputPreference.Automatic);
        Assert.Equal(converted, hint != ConversionHint.None);
        Assert.Equal(converted, EngineRouter.AlwaysConverted(kind));
    }
}
