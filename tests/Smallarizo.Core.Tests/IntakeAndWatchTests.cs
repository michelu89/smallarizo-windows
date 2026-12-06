namespace Smallarizo.Core.Tests;

public class FileIntakeTests
{
    static readonly byte[] PngHead = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 1, 2, 3, 4];

    [Fact]
    public void FoldersAreWalkedNaturallyHiddenSkippedDuplicatesDropped()
    {
        var folder = TempFolder.Make("Intake");
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "sub"));
            File.WriteAllBytes(Path.Combine(folder, "img10.png"), PngHead);
            File.WriteAllBytes(Path.Combine(folder, "img2.png"), PngHead);
            File.WriteAllBytes(Path.Combine(folder, "sub", "inner.png"), PngHead);
            File.WriteAllBytes(Path.Combine(folder, ".hidden.png"), PngHead);
            File.WriteAllText(Path.Combine(folder, "notes.txt"), "hello");
            File.WriteAllBytes(Path.Combine(folder, "drawing.psd"), [0x38, 0x42, 0x50, 0x53]);
            File.WriteAllText(Path.Combine(folder, "doc.pdf"), "%PDF-1.4\n%%EOF");
            File.WriteAllText(Path.Combine(folder, "logo.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
            File.WriteAllBytes(Path.Combine(folder, "broken.jpg"), [1, 2, 3]);

            var intake = new FileIntake(new FakeProbe());
            var result = intake.Resolve([folder, Path.Combine(folder, "img2.png")]);
            var names = result.Items.Select(i => Path.GetFileName(i.Path)).ToList();
            Assert.Equal(["broken.jpg", "doc.pdf", "img2.png", "img10.png", "logo.svg", "inner.png"], names);
            Assert.Equal(1, result.DuplicatesDropped);
            Assert.Equal(2, result.SkippedUnsupported);
            Assert.Contains("notes.txt", result.SkippedNames);
            Assert.Contains("drawing.psd", result.SkippedNames);
            Assert.False(result.Items.Single(i => i.Path.EndsWith("broken.jpg")).IsReadable);
            Assert.Equal(5000, result.Items.Single(i => i.Path.EndsWith("img2.png")).PixelCount);
            Assert.True(result.Items.Single(i => i.Kind == ImageKind.Pdf).IsReadable);
            var topHidden = intake.Resolve([Path.Combine(folder, ".hidden.png")]);
            Assert.Single(topHidden.Items);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void ContentWinsOverTheExtension()
    {
        var folder = TempFolder.Make("Sniff");
        try
        {
            var path = Path.Combine(folder, "really-a-png.jpg");
            File.WriteAllBytes(path, PngHead);
            var item = new FileIntake(new FakeProbe()).Inspect(path)!;
            Assert.Equal(ImageKind.Png, item.Kind);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void MagicBytes()
    {
        Assert.Equal(ImageKind.Jpeg, ImageKindExtensions.Sniff([0xFF, 0xD8, 0xFF, 0xE0]));
        Assert.Equal(ImageKind.Gif, ImageKindExtensions.Sniff("GIF89a"u8));
        Assert.Equal(ImageKind.Webp, ImageKindExtensions.Sniff("RIFF\0\0\0\0WEBPVP8 "u8));
        Assert.Equal(ImageKind.Avif, ImageKindExtensions.Sniff("\0\0\0\u001Cftypavif\0\0\0\0avifmif1"u8));
        Assert.Equal(ImageKind.Heic, ImageKindExtensions.Sniff("\0\0\0\u0018ftypheic\0\0\0\0mif1heic"u8));
        Assert.Equal(ImageKind.Jxl, ImageKindExtensions.Sniff([0xFF, 0x0A, 0, 0]));
        Assert.Equal(ImageKind.Pdf, ImageKindExtensions.Sniff("%PDF-1.7"u8));
        Assert.Equal(ImageKind.Tiff, ImageKindExtensions.Sniff([0x49, 0x49, 0x2A, 0]));
        Assert.Null(ImageKindExtensions.Sniff("8BPS"u8));
    }

    [Fact]
    public void NaturalSort()
    {
        var names = new[] { "b10", "b2", "a", "B1", "b02x" };
        Array.Sort(names, NaturalComparer.Instance);
        Assert.Equal(["a", "B1", "b2", "b02x", "b10"], names);
    }

    [Fact]
    public void DragVerdicts()
    {
        Assert.Equal(DragVerdictKind.Show, Core.DragVerdicts.Verdict(["C:\\a\\photo.JPG"], false, [], false).Kind);
        Assert.Equal(DragVerdictKind.Hide, Core.DragVerdicts.Verdict(["C:\\a\\notes.txt", "C:\\a\\x.zip"], false, [], false).Kind);
        Assert.Equal(DragVerdictKind.Show, Core.DragVerdicts.Verdict([], true, ["attachment.png"], false).Kind);
        Assert.Equal(DragVerdictKind.Hide, Core.DragVerdicts.Verdict([], true, ["mail.msg"], false).Kind);
        Assert.Equal(DragVerdictKind.Show, Core.DragVerdicts.Verdict([], false, [], true).Kind);
        var folder = TempFolder.Make("Verdict");
        try
        {
            Assert.Equal(DragVerdictKind.CheckFolders, Core.DragVerdicts.Verdict([folder], false, [], false).Kind);
            Assert.False(Core.DragVerdicts.FolderContainsSupported([folder]));
            Directory.CreateDirectory(Path.Combine(folder, "deep"));
            File.WriteAllBytes(Path.Combine(folder, "deep", "x.webp"), [1]);
            Assert.True(Core.DragVerdicts.FolderContainsSupported([folder]));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}

public class ScreenshotWatchTests
{
    static readonly DateTimeOffset Start = DateTimeOffset.FromUnixTimeSeconds(1_000_000);

    static ScreenshotWatchPolicy.Candidate Candidate(string name, double seconds, bool image = true, bool screenshot = true) =>
        new($"C:\\S\\{name}", Start.AddSeconds(seconds), image, screenshot);

    static readonly HashSet<string> None = [];

    [Fact]
    public void NewScreenshotIsOffered() =>
        Assert.True(ScreenshotWatchPolicy.ShouldOffer(Candidate("Screenshot 1.png", 10), Start, Start.AddSeconds(12), None, None));

    [Fact]
    public void OthersAreNotOffered()
    {
        var now = Start.AddSeconds(12);
        Assert.False(ScreenshotWatchPolicy.ShouldOffer(Candidate("old.png", -3600), Start, now, None, None));
        Assert.False(ScreenshotWatchPolicy.ShouldOffer(Candidate("a.png", 10), Start, now, new HashSet<string> { "a.png" }, None));
        Assert.False(ScreenshotWatchPolicy.ShouldOffer(Candidate("b.png", 10), Start, now, None, new HashSet<string> { "b.png" }));
        Assert.False(ScreenshotWatchPolicy.ShouldOffer(Candidate("Image-klein.png", 10), Start, now, None, None));
        Assert.False(ScreenshotWatchPolicy.ShouldOffer(Candidate("photo.jpg", 10, screenshot: false), Start, now, None, None));
        Assert.False(ScreenshotWatchPolicy.ShouldOffer(Candidate("notiz.txt", 10, image: false), Start, now, None, None));
        Assert.False(ScreenshotWatchPolicy.ShouldOffer(Candidate(".tmp.png", 10), Start, now, None, None));
        Assert.False(ScreenshotWatchPolicy.ShouldOffer(Candidate("c.png", 10), Start, Start.AddSeconds(100), None, None));
    }

    [Fact]
    public void BurstIsReleasedAsOneBatch()
    {
        var batcher = new BurstBatcher(TimeSpan.FromSeconds(1.5));
        batcher.Add("C:\\S\\a.png", Start);
        batcher.Add("C:\\S\\b.png", Start.AddSeconds(0.8));
        Assert.Null(batcher.FlushIfDue(Start.AddSeconds(1.5)));
        batcher.Add("C:\\S\\c.png", Start.AddSeconds(1.6));
        batcher.Add("C:\\S\\c.png", Start.AddSeconds(1.7));
        Assert.Null(batcher.FlushIfDue(Start.AddSeconds(3.0)));
        Assert.Equal(["C:\\S\\a.png", "C:\\S\\b.png", "C:\\S\\c.png"], batcher.FlushIfDue(Start.AddSeconds(3.3)));
        Assert.True(batcher.IsEmpty);
        Assert.Null(batcher.FlushIfDue(Start.AddSeconds(10)));
    }
}

public class QualityGuardTests
{
    static byte[] Gradient(int w, int h, int noise = 0)
    {
        var data = new byte[w * h * 4];
        var random = new Random(7);
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                var v = (x * 255 / Math.Max(1, w - 1) + (noise > 0 ? random.Next(-noise, noise) : 0));
                data[i] = (byte)Math.Clamp(v, 0, 255);
                data[i + 1] = (byte)Math.Clamp(y * 255 / Math.Max(1, h - 1), 0, 255);
                data[i + 2] = 128;
                data[i + 3] = 255;
            }
        }
        return data;
    }

    [Fact]
    public void IdenticalImagesScoreOneAndNoiseLowersTheScore()
    {
        var a = Gradient(300, 200);
        var reference = QualityGuard.Reference(a, 300, 200, 1200);
        Assert.Equal(1.0, QualityGuard.Ssim(reference, a, 300, 200, 1200), 4);
        var noisy = QualityGuard.Ssim(reference, Gradient(300, 200, 40), 300, 200, 1200);
        Assert.True(noisy < 0.95, $"noisy {noisy}");
        var slight = QualityGuard.Ssim(reference, Gradient(300, 200, 3), 300, 200, 1200);
        Assert.True(slight > noisy && slight > 0.9, $"slight {slight}");
    }

    [Fact]
    public void AnalysisSizeCapsTheLongEdge()
    {
        Assert.Equal((1024, 768), QualityGuard.AnalysisSize(4000, 3000));
        Assert.Equal((300, 200), QualityGuard.AnalysisSize(300, 200));
        var big = Gradient(2048, 100);
        Assert.Equal(1024, QualityGuard.Reference(big, 2048, 100, 2048 * 4).Width);
    }

    [Fact]
    public async Task LowestPassingQualityBinarySearch()
    {
        var calls = new List<double>();
        var found = await QualityGuard.LowestPassingQuality(0.30, 0.95, 6, 0.985, q =>
        {
            calls.Add(q);
            return Task.FromResult((q, q >= 0.62 ? 0.99 : 0.9));
        }, CancellationToken.None);
        Assert.NotNull(found);
        Assert.InRange(found.Value.Quality, 0.62, 0.64);
        Assert.Equal(7, calls.Count);
        var none = await QualityGuard.LowestPassingQuality(0.3, 0.95, 6, 0.985, q => Task.FromResult((q, 0.5)), CancellationToken.None);
        Assert.Null(none);
    }

    [Fact]
    public void QualityLevelsFromSsim()
    {
        Assert.Equal(QualityLevel.NoVisibleDifference, QualityLevels.FromSsim(0.99));
        Assert.Equal(QualityLevel.SlightlyVisible, QualityLevels.FromSsim(0.96));
        Assert.Equal(QualityLevel.ClearlyVisible, QualityLevels.FromSsim(0.9));
    }
}
