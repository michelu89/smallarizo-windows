using System.Globalization;

namespace Smallarizo.Core.Tests;

public class ResultDescriptionTests
{
    static JobResult Result(ImageKind source = ImageKind.Heic, ImageKind output = ImageKind.Jpeg, long original = 4_000_000, long outBytes = 1_000_000,
        int? before = 4032, int? after = 2560, PassThroughReason? pass = null, bool missed = false) => new()
        {
            JobId = Guid.NewGuid(),
            SourcePath = "C:\\x\\a",
            OutputPath = "C:\\y\\a",
            OutputKind = output,
            OriginalBytes = original,
            OutputBytes = outBytes,
            PassThrough = pass,
            MissedTarget = missed,
            SourceKind = source,
            SourceLongEdge = before,
            OutputLongEdge = after,
        };

    static ResultDescription D(ResultDescriptionKind kind, long bytes = 0, ImageKind? format = null, int? edge = null) => new(kind, bytes, format, edge);

    [Fact]
    public void FormatChangeAndResizeAreNamed()
    {
        Assert.Equal(D(ResultDescriptionKind.Changed, format: ImageKind.Jpeg, edge: 2560), ResultDescription.Describe([Result()], null));
        Assert.Equal(D(ResultDescriptionKind.Changed), ResultDescription.Describe([Result(ImageKind.Jpeg, ImageKind.Jpeg, after: 4032)], null));
        Assert.Equal(D(ResultDescriptionKind.Changed, format: ImageKind.Jpeg), ResultDescription.Describe([Result(ImageKind.Png, ImageKind.Jpeg, after: 4032)], null));
        Assert.Equal(D(ResultDescriptionKind.Changed, edge: 2560), ResultDescription.Describe([Result(ImageKind.Jpeg, ImageKind.Jpeg)], null));
    }

    [Fact]
    public void TargetSizeOutcomes()
    {
        Assert.Equal(D(ResultDescriptionKind.FitsTarget, 5_000_000), ResultDescription.Describe([Result(original: 9_000_000, outBytes: 4_800_000)], 5_000_000));
        Assert.Equal(D(ResultDescriptionKind.AlreadyUnderTarget, 5_000_000), ResultDescription.Describe([Result(original: 3_000_000, outBytes: 2_500_000)], 5_000_000));
        Assert.Equal(D(ResultDescriptionKind.TargetMissed, 5_000_000), ResultDescription.Describe([Result(original: 9_000_000, outBytes: 6_000_000, missed: true)], 5_000_000));
    }

    [Fact]
    public void UnchangedFiles()
    {
        Assert.Equal(D(ResultDescriptionKind.AlreadyOptimal), ResultDescription.Describe([Result(pass: PassThroughReason.AlreadyOptimal)], null));
        Assert.Equal(D(ResultDescriptionKind.AnimatedUnchanged), ResultDescription.Describe([Result(pass: PassThroughReason.Animated)], null));
        Assert.Equal(D(ResultDescriptionKind.SignedPdfUnchanged), ResultDescription.Describe([Result(ImageKind.Pdf, ImageKind.Pdf, pass: PassThroughReason.SignedPdf)], null));
        Assert.Equal(D(ResultDescriptionKind.AlreadyUnderTarget, 2_000_000), ResultDescription.Describe([Result(original: 1_000_000, pass: PassThroughReason.AlreadyOptimal)], 2_000_000));
        Assert.Null(ResultDescription.Describe([], null));
        Assert.Equal(D(ResultDescriptionKind.VectorCleaned), ResultDescription.Describe([Result(ImageKind.Svg, ImageKind.Svg)], null));
    }

    [Fact]
    public void QuickChoicesMapToByteBudgets()
    {
        Assert.Equal(1_000_000, TargetSizeChoice.OneMB.Bytes(7));
        Assert.Equal(2_000_000, TargetSizeChoice.TwoMB.Bytes(7));
        Assert.Equal(5_000_000, TargetSizeChoice.FiveMB.Bytes(7));
        Assert.Equal(750_000, TargetSizeChoice.Custom.Bytes(0.75));
        Assert.Equal(50_000, TargetSizeChoice.Custom.Bytes(0));
    }

    [Fact]
    public void CustomValueIsSortedIn()
    {
        Assert.Equal(new long[] { 1_000_000, 2_000_000, 3_000_000, 5_000_000 }, TargetSizes.OrderedOptions(3).Select(o => o.Bytes));
        Assert.Equal([TargetSizeChoice.Custom, TargetSizeChoice.OneMB, TargetSizeChoice.TwoMB, TargetSizeChoice.FiveMB], TargetSizes.OrderedOptions(0.5).Select(o => o.Choice));
        Assert.Equal([TargetSizeChoice.OneMB, TargetSizeChoice.TwoMB, TargetSizeChoice.FiveMB, TargetSizeChoice.Custom], TargetSizes.OrderedOptions(10).Select(o => o.Choice));
    }

    [Fact]
    public void CustomEqualToFixedAppearsOnce()
    {
        Assert.Equal([TargetSizeChoice.OneMB, TargetSizeChoice.TwoMB, TargetSizeChoice.FiveMB], TargetSizes.OrderedOptions(2).Select(o => o.Choice));
        Assert.Equal(TargetSizeChoice.TwoMB, TargetSizes.DisplayedSelection(TargetSizeChoice.Custom, 2));
        Assert.Equal(TargetSizeChoice.Custom, TargetSizes.DisplayedSelection(TargetSizeChoice.Custom, 3));
        Assert.Equal(TargetSizeChoice.FiveMB, TargetSizes.DisplayedSelection(TargetSizeChoice.FiveMB, 3));
    }

    [Fact]
    public void QualityAlternativeSwapsBothWays()
    {
        var result = Result(ImageKind.Jpeg, ImageKind.Jpeg) with
        {
            Level = QualityLevel.SlightlyVisible,
            Alternative = new ResultAlternative("C:\\y\\better.jpg", ImageKind.Jpeg, 2_000_000, QualityLevel.NoVisibleDifference),
        };
        Assert.True(result.OffersBetterQuality);
        var swapped = result.Swapped()!;
        Assert.Equal(2_000_000, swapped.OutputBytes);
        Assert.Equal(QualityLevel.NoVisibleDifference, swapped.Level);
        Assert.False(swapped.OffersBetterQuality);
        var back = swapped.Swapped()!;
        Assert.Equal(result.OutputPath, back.OutputPath);
        Assert.Equal(result.OutputBytes, back.OutputBytes);
    }

    [Fact]
    public void ASwapKnowsWhetherTheOtherResultFits()
    {
        var result = Result(ImageKind.Jpeg, ImageKind.Jpeg) with
        {
            Level = QualityLevel.SlightlyVisible,
            Budget = 1_500_000,
            Alternative = new ResultAlternative("C:/y/better.jpg", ImageKind.Jpeg, 2_000_000, QualityLevel.NoVisibleDifference),
        };
        var swapped = result.Swapped()!;
        Assert.True(swapped.MissedTarget);
        Assert.False(swapped.Swapped()!.MissedTarget);
    }

    [Fact]
    public void NumbersFollowTheLanguage()
    {
        var de = CultureInfo.GetCultureInfo("de-DE");
        var en = CultureInfo.GetCultureInfo("en-US");
        Assert.Equal("1,2 MB", Formatting.Bytes(1_234_567, de));
        Assert.Equal("1.2 MB", Formatting.Bytes(1_234_567, en));
        Assert.Equal("2 MB", Formatting.Bytes(2_000_000, en));
        Assert.Equal("820 KB", Formatting.Bytes(820_000, en));
        Assert.Equal("\u221276 %", Formatting.ReductionLabel(0.76, de));
        Assert.Equal("\u221276%", Formatting.ReductionLabel(0.76, en));
        Assert.Equal("-klein", Formatting.OutputSuffix("de-DE"));
        Assert.Equal("-small", Formatting.OutputSuffix("en-US"));
        Assert.Equal("a, b, c …", Formatting.NameList(["a", "b", "c", "d"]));
    }

    [Fact]
    public void MailSizeOffer()
    {
        Assert.True(MailSizePolicy.ShouldOfferShrinking(5_000_001));
        Assert.False(MailSizePolicy.ShouldOfferShrinking(5_000_000));
    }

    [Fact]
    public void ConversionHints()
    {
        Assert.Equal(ConversionHint.PngOrJpeg, DragHints.For([ImageKind.Jpeg, ImageKind.Tiff], OutputPreference.Automatic).Hint);
        Assert.Equal(ConversionHint.GifAsPng, DragHints.For([ImageKind.Gif], OutputPreference.Automatic).Hint);
        Assert.Equal(ConversionHint.None, DragHints.For([ImageKind.Jpeg], OutputPreference.Automatic).Hint);
        Assert.Equal(ConversionHint.WillBeWebp, DragHints.For([ImageKind.Png], OutputPreference.Webp).Hint);
        Assert.Equal(ConversionHint.None, DragHints.For([ImageKind.Webp, ImageKind.Pdf], OutputPreference.Webp).Hint);
        Assert.Equal(ConversionHint.None, DragHints.For([ImageKind.Tiff], OutputPreference.KeepOriginal).Hint);
    }

    [Fact]
    public void UnreachableTargetIsReportedEvenWhenTheOriginalWasKept()
    {
        Assert.Equal(D(ResultDescriptionKind.TargetMissed, 2_000_000),
            ResultDescription.Describe([Result(original: 3_000_000, outBytes: 3_000_000, pass: PassThroughReason.AlreadyOptimal, missed: true)], 2_000_000));
        Assert.Equal(D(ResultDescriptionKind.TargetMissed, 2_000_000),
            ResultDescription.Describe([Result(original: 3_000_000, outBytes: 3_000_000, pass: PassThroughReason.AlreadyOptimal, missed: true),
                Result(original: 1_000_000, outBytes: 500_000)], 2_000_000));
    }
}
