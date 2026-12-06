using System.Globalization;
using System.Text.RegularExpressions;
using Smallarizo.Imaging.Tests;

namespace Smallarizo.Pdf.Tests;

public sealed class PdfPreflightTests
{
    static Job JobFor(string path, Goal goal, long? target = null, string? password = null)
    {
        var item = new FileIntake(new ImageProbe(PdfPreflight.IsReadable)).Inspect(path)!;
        var job = Job.Batch([item], goal, target)[0];
        return password != null ? job.WithPassword(password) : job;
    }

    internal static Task<CompressionOutput> Compress(string path, Goal goal, long? target = null, string? password = null, Action<int, int>? pages = null) =>
        new PdfEngine().CompressAsync(JobFor(path, goal, target, password), _ => { }, pages ?? ((_, _) => { }), CancellationToken.None);

    [Fact]
    public async Task SignedPdfsAreRecognisedAndPassedThroughUntouched()
    {
        var folder = TestImages.Folder("Signed");
        var path = TestPdfs.WriteSigned(Path.Combine(folder, "signed.pdf"));
        Assert.True(PdfPreflight.Inspect(path, null).IsSigned);
        var output = await Compress(path, Goal.Auto);
        Assert.Equal(PassThroughReason.SignedPdf, output.PassThrough);
        Assert.Equal(File.ReadAllBytes(path), output.Data);
        Directory.Delete(folder, true);
    }

    [Fact]
    public void EncryptedPdfsNeedThePasswordAndAWrongOneIsReported()
    {
        var folder = TestImages.Folder("Locked");
        var path = TestPdfs.Write(Path.Combine(folder, "locked.pdf"), 1, 600, "secret", "owner");
        Assert.Equal(CompressionError.PasswordRequired, Assert.Throws<CompressionException>(() => PdfPreflight.Inspect(path, null)).Error);
        Assert.Equal(CompressionError.WrongPassword, Assert.Throws<CompressionException>(() => PdfPreflight.Inspect(path, "wrong")).Error);
        var ok = PdfPreflight.Inspect(path, "secret");
        Assert.True(ok.IsEncrypted);
        Assert.False(ok.IsSigned);
        Assert.Equal(1, ok.PageCount);
        Assert.True(PdfPreflight.IsReadable(path));
        Directory.Delete(folder, true);
    }

    [Fact]
    public void PdfsAreTakenInByFileIntake()
    {
        var folder = TestImages.Folder("PdfIntake");
        var path = TestPdfs.Write(Path.Combine(folder, "a.pdf"), 1, 300);
        var item = new FileIntake(new ImageProbe(PdfPreflight.IsReadable)).Inspect(path)!;
        Assert.Equal(ImageKind.Pdf, item.Kind);
        Assert.True(item.IsReadable);
        var broken = Path.Combine(folder, "b.pdf");
        File.WriteAllText(broken, "%PDF-1.7\nnothing here");
        Assert.False(new FileIntake(new ImageProbe(PdfPreflight.IsReadable)).Inspect(broken)!.IsReadable);
        Directory.Delete(folder, true);
    }
}

public sealed class PdfCompressionTests
{
    [Fact]
    public async Task TextIsIdenticalAndTheFileIsClearlySmaller()
    {
        var folder = TestImages.Folder("PdfText");
        var path = TestPdfs.Write(Path.Combine(folder, "report.pdf"), 3, 2400);
        var original = File.ReadAllBytes(path);
        int last = 0, total = 0;
        var output = await PdfPreflightTests.Compress(path, Goal.Auto, pages: (page, pages) => { last = page; total = pages; });
        Assert.False(output.IsPassThrough);
        Assert.True(output.Data.Length < 0.6 * original.Length, $"{output.Data.Length} of {original.Length}");
        Assert.Equal(TestPdfs.TextLines(original).Order(), TestPdfs.TextLines(output.Data).Order());
        Assert.Equal(60, TestPdfs.TextLines(output.Data).Count);
        var result = Path.Combine(folder, "out.pdf");
        File.WriteAllBytes(result, output.Data);
        Assert.Equal(3, PdfPreflight.Inspect(result, null).PageCount);
        Assert.Equal(3, last);
        Assert.Equal(3, total);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task AnEncryptedPdfStaysEncryptedAndOpensWithTheSamePassword()
    {
        var folder = TestImages.Folder("PdfCrypt");
        var path = TestPdfs.Write(Path.Combine(folder, "locked.pdf"), 1, 2400, "secret", "owner");
        var output = await PdfPreflightTests.Compress(path, Goal.Auto, password: "secret");
        Assert.True(output.Data.Length < new FileInfo(path).Length);
        var result = Path.Combine(folder, "out.pdf");
        File.WriteAllBytes(result, output.Data);
        Assert.Equal(CompressionError.PasswordRequired, Assert.Throws<CompressionException>(() => PdfPreflight.Inspect(result, null)).Error);
        Assert.Equal(CompressionError.WrongPassword, Assert.Throws<CompressionException>(() => PdfPreflight.Inspect(result, "wrong")).Error);
        Assert.True(PdfPreflight.Inspect(result, "secret").IsEncrypted);
        Assert.Contains(ResultNote.StillEncrypted, output.Notes);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task AReachableTargetSizeIsMet()
    {
        var folder = TestImages.Folder("PdfTarget");
        var path = TestPdfs.Write(Path.Combine(folder, "large.pdf"), 4, 3000);
        var target = new FileInfo(path).Length / 6;
        var output = await PdfPreflightTests.Compress(path, Goal.CustomSize, target);
        Assert.True(output.Data.Length <= target, $"{output.Data.Length} > {target}");
        Assert.False(output.MissedTarget);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task AnUnreachableTargetIsReportedHonestlyWithTheSmallestVersion()
    {
        var folder = TestImages.Folder("PdfMiss");
        var path = TestPdfs.Write(Path.Combine(folder, "text.pdf"), 4, 1500);
        var output = await PdfPreflightTests.Compress(path, Goal.CustomSize, 2_000);
        Assert.True(output.MissedTarget);
        Assert.True(output.Data.Length > 2_000);
        var result = Path.Combine(folder, "out.pdf");
        File.WriteAllBytes(result, output.Data);
        Assert.Equal(4, PdfPreflight.Inspect(result, null).PageCount);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task DuplicateImagesAreMerged()
    {
        var folder = TestImages.Folder("PdfDup");
        var path = TestPdfs.Write(Path.Combine(folder, "dup.pdf"), 2, 1800, duplicateImage: true);
        var output = await PdfPreflightTests.Compress(path, Goal.Auto);
        Assert.True(output.Data.Length < new FileInfo(path).Length);
        Assert.Equal(TestPdfs.TextLines(File.ReadAllBytes(path)).Order(), TestPdfs.TextLines(output.Data).Order());
        var images = Regex.Matches(TestPdfs.Everything(output.Data), @"/Subtype\s*/Image").Count;
        Assert.True(images <= 2, $"{images} image objects");
        Directory.Delete(folder, true);
    }

    [Fact]
    public void LevelsFollowTheImageSettings()
    {
        var automatic = PdfEngine.Settings(Goal.Auto);
        Assert.Equal(QualityLevel.NoVisibleDifference, PdfEngine.Level(automatic.Dpi, automatic.Quality));
        Assert.Equal(QualityLevel.SlightlyVisible, PdfEngine.Level(120, 0.65));
        var smallest = PdfEngine.Settings(Goal.Smallest);
        Assert.Equal(QualityLevel.ClearlyVisible, PdfEngine.Level(smallest.Dpi, smallest.Quality));
    }

    [Fact]
    public async Task AtMostIsNeverLargerThanAutomaticAndATightTargetOffersAutomaticBack()
    {
        var folder = TestImages.Folder("PdfAtMost");
        var path = TestPdfs.Write(Path.Combine(folder, "r.pdf"), 2, 2400);
        var automatic = await PdfPreflightTests.Compress(path, Goal.Auto);
        var generous = await PdfPreflightTests.Compress(path, Goal.CustomSize, automatic.Data.Length * 3L);
        Assert.True(Math.Abs(generous.Data.Length - automatic.Data.Length) <= Math.Max(automatic.Data.Length / 100, 64));
        Assert.Equal(QualityLevel.NoVisibleDifference, generous.Level);
        Assert.Null(generous.Alternative);
        var tight = await PdfPreflightTests.Compress(path, Goal.CustomSize, automatic.Data.Length / 3L);
        Assert.True(tight.Level?.SacrificesQuality());
        Assert.NotNull(tight.Alternative);
        Assert.Equal(QualityLevel.NoVisibleDifference, tight.Alternative.Level);
        Assert.True(tight.Alternative.Data.Length > tight.Data.Length);
        Directory.Delete(folder, true);
    }
}

public sealed class PdfMergerTests
{
    static List<(double Width, double Height)> MediaBoxes(byte[] pdf) =>
        Regex.Matches(TestPdfs.Everything(pdf), @"/MediaBox\s*\[\s*0\s+0\s+([\d.]+)\s+([\d.]+)\s*\]")
            .Select(m => (double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)))
            .ToList();

    [Fact]
    public void PdfsAndImagesBecomeOnePdfInTheGivenOrderAndAllTextIsKept()
    {
        var folder = TestImages.Folder("Merge");
        var first = TestPdfs.Write(Path.Combine(folder, "a.pdf"), 2, 600);
        var photo = TestImages.WriteJpeg(Path.Combine(folder, "quer.jpg"), TestImages.Photo(1200, 800), exif: TestImages.GpsExif());
        var second = TestPdfs.Write(Path.Combine(folder, "b.pdf"), 3, 600);
        var result = PdfMerger.Merge([new(first, ImageKind.Pdf), new(photo, ImageKind.Jpeg), new(second, ImageKind.Pdf)],
            Path.Combine(folder, "out", "Combined.pdf"));
        Assert.Equal(6, result.PageCount);
        Assert.Equal(6, PdfPreflight.Inspect(result.Path, null).PageCount);
        var merged = File.ReadAllBytes(result.Path);
        var text = TestPdfs.TextLines(merged);
        foreach (var source in new[] { first, second })
        {
            foreach (var line in TestPdfs.TextLines(File.ReadAllBytes(source))) Assert.Contains(line, text);
        }
        Assert.Contains(MediaBoxes(merged), box => Math.Abs(box.Width - PdfMerger.PageWidth) < 0.5 && Math.Abs(box.Height - PdfMerger.PageWidth * 800 / 1200) < 0.5);
        Assert.Empty(result.Notes);
        Assert.DoesNotContain("SN-1234567890", TestPdfs.Everything(merged));
        Directory.Delete(folder, true);
    }

    [Fact]
    public void ExifOrientationIsAppliedSoARotatedPhotoBecomesAPortraitPage()
    {
        var folder = TestImages.Folder("MergeRot");
        var rotated = TestImages.WriteJpeg(Path.Combine(folder, "r.jpg"), TestImages.Photo(600, 400), exif: TestImages.OrientationExif(6));
        var other = TestImages.WritePng(Path.Combine(folder, "q.png"), TestImages.Photo(300, 300));
        var result = PdfMerger.Merge([new(rotated, ImageKind.Jpeg), new(other, ImageKind.Png)], Path.Combine(folder, "o.pdf"));
        Assert.Contains(MediaBoxes(File.ReadAllBytes(result.Path)),
            box => box.Height > box.Width && Math.Abs(box.Height - PdfMerger.PageWidth * 600 / 400) < 0.5);
        Directory.Delete(folder, true);
    }

    [Fact]
    public void EncryptedPdfsNeedTheirPasswordAndTheResultHasNone()
    {
        var folder = TestImages.Folder("MergeLock");
        var locked = TestPdfs.Write(Path.Combine(folder, "locked.pdf"), 1, 300, "secret");
        var open = TestPdfs.Write(Path.Combine(folder, "offen.pdf"), 1, 300);
        Assert.Equal(CompressionError.PasswordRequired, Assert.Throws<CompressionException>(() =>
            PdfMerger.Merge([new(locked, ImageKind.Pdf), new(open, ImageKind.Pdf)], Path.Combine(folder, "x.pdf"))).Error);
        Assert.Equal(CompressionError.WrongPassword, Assert.Throws<CompressionException>(() =>
            PdfMerger.Merge([new(locked, ImageKind.Pdf, "wrong"), new(open, ImageKind.Pdf)], Path.Combine(folder, "x.pdf"))).Error);
        var result = PdfMerger.Merge([new(locked, ImageKind.Pdf, "secret"), new(open, ImageKind.Pdf)], Path.Combine(folder, "y.pdf"));
        Assert.Contains(MergeNote.PasswordRemoved, result.Notes);
        var preflight = PdfPreflight.Inspect(result.Path, null);
        Assert.False(preflight.IsEncrypted);
        Assert.Equal(2, preflight.PageCount);
        Directory.Delete(folder, true);
    }

    [Fact]
    public void SignedAndAnimatedSourcesAreNoted()
    {
        var folder = TestImages.Folder("MergeNotes");
        var signed = TestPdfs.WriteSigned(Path.Combine(folder, "signiert.pdf"));
        var animated = TestImages.WriteAnimatedPng(Path.Combine(folder, "anim.png"));
        var result = PdfMerger.Merge([new(signed, ImageKind.Pdf), new(animated, ImageKind.Png)], Path.Combine(folder, "n.pdf"));
        Assert.Equal(new HashSet<MergeNote> { MergeNote.SignatureInvalidated, MergeNote.AnimatedFirstFrameOnly }, result.Notes);
        Assert.Equal(2, result.PageCount);
        Assert.False(PdfPreflight.Inspect(result.Path, null).IsSigned);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task TheMergedResultGoesThroughThePdfEngine()
    {
        var folder = TestImages.Folder("MergeTarget");
        var pdf = TestPdfs.Write(Path.Combine(folder, "report.pdf"), 2, 2400);
        var photos = Enumerable.Range(0, 3)
            .Select(i => TestImages.WriteJpeg(Path.Combine(folder, $"p{i}.jpg"), TestImages.Photo(3000, 2000, seed: (ulong)(i + 3))))
            .ToList();
        var merged = PdfMerger.Merge([new(pdf, ImageKind.Pdf), .. photos.Select(p => new MergeSource(p, ImageKind.Jpeg))],
            Path.Combine(folder, "m.pdf"));
        var output = await PdfPreflightTests.Compress(merged.Path, Goal.CustomSize, 1_000_000);
        Assert.True(output.Data.Length <= 1_000_000, $"{output.Data.Length}");
        Assert.False(output.MissedTarget);
        var result = Path.Combine(folder, "out.pdf");
        File.WriteAllBytes(result, output.Data);
        Assert.Equal(5, PdfPreflight.Inspect(result, null).PageCount);
        var missed = await PdfPreflightTests.Compress(merged.Path, Goal.CustomSize, 50_000);
        Assert.Equal(missed.Data.Length > 50_000, missed.MissedTarget);
        Assert.True((await PdfPreflightTests.Compress(merged.Path, Goal.CustomSize, 2_000)).MissedTarget);
        Directory.Delete(folder, true);
    }
}
