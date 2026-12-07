using Smallarizo.Imaging.Metadata;

namespace Smallarizo.Imaging.Tests;

public sealed class ImageEngineTests
{
    public static TheoryData<Goal> Goals => [.. GoalExtensions.All];

    [Theory]
    [MemberData(nameof(Goals))]
    public async Task ResultsAreNeverLargerThanTheOriginal(Goal goal)
    {
        var folder = TestImages.Folder("NeverLarger");
        string[] files =
        [
            TestImages.WriteJpeg(Path.Combine(folder, "photo.jpg"), TestImages.Photo(900, 600)),
            TestImages.WriteJpeg(Path.Combine(folder, "small.jpg"), TestImages.Photo(300, 200), 0.25),
            TestImages.WritePng(Path.Combine(folder, "shot.png"), TestImages.Graphic(900, 600)),
            TestImages.WritePng(Path.Combine(folder, "alpha.png"), TestImages.Photo(600, 600, alpha: true)),
        ];
        foreach (var file in files)
        {
            var job = TestImages.JobFor(file, goal);
            var output = await new ImageEngine().CompressAsync(job, _ => { }, (_, _) => { }, CancellationToken.None);
            Assert.True(output.Data.Length <= job.OriginalBytes, $"{Path.GetFileName(file)} grew with {goal}");
            Assert.NotNull(ImageCodec.DecodeBytes(output.Data));
        }
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task AFileThatIsAlreadyOptimalIsPassedThrough()
    {
        var folder = TestImages.Folder("Optimal");
        var path = TestImages.WriteJpeg(Path.Combine(folder, "tiny.jpg"), TestImages.Photo(240, 160), 0.2);
        var output = await TestImages.Compress(path, Goal.Auto);
        Assert.True(output.IsPassThrough);
        Assert.True(output.Data.Length <= new FileInfo(path).Length);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task AutoKeepsLumaSsimAtOrAbove0985()
    {
        var folder = TestImages.Folder("Ssim");
        var path = TestImages.WriteJpeg(Path.Combine(folder, "photo.jpg"), TestImages.Photo(1600, 1200));
        var output = await TestImages.Compress(path, Goal.Auto);
        Assert.False(output.IsPassThrough);
        Assert.Equal(ImageKind.Jpeg, output.Kind);
        Assert.True(output.Data.Length < new FileInfo(path).Length);
        var ssim = TestImages.Ssim(TestImages.Decode(File.ReadAllBytes(path)), TestImages.Decode(output.Data));
        Assert.True(ssim >= 0.985, $"ssim {ssim}");
        Assert.True((output.Quality ?? 1) < 0.95);
        Directory.Delete(folder, true);
    }

    [Fact]
    public void SsimIsOneForIdenticalImagesAndDropsForDistortedOnes()
    {
        var a = TestImages.Photo(400, 300);
        var b = TestImages.Photo(400, 300, noise: 90, seed: 42);
        Assert.True(TestImages.Ssim(a, a) > 0.9999);
        Assert.True(TestImages.Ssim(a, b) < 0.9);
    }

    [Theory]
    [InlineData(Goal.Auto)]
    [InlineData(Goal.Messenger)]
    [InlineData(Goal.Email5MB)]
    public async Task GpsAndSerialNumbersAreRemoved(Goal goal)
    {
        var folder = TestImages.Folder("Gps");
        var path = TestImages.WriteJpeg(Path.Combine(folder, "gps.jpg"), TestImages.Photo(1200, 800), exif: TestImages.GpsExif());
        var input = ExifCodec.Parse(JpegFile.Read(File.ReadAllBytes(path)).Exif!);
        Assert.NotEmpty(input!.Gps);
        var output = await TestImages.Compress(path, goal);
        var exif = ExifCodec.Parse(JpegFile.Read(output.Data).Exif ?? []);
        Assert.NotNull(exif);
        Assert.Empty(exif.Gps);
        Assert.Null(exif.Find(Tags.BodySerialNumber));
        Assert.Null(exif.Find(Tags.LensSerialNumber));
        Assert.Equal("2026:11:13 12:00:00\0", System.Text.Encoding.ASCII.GetString(exif.Find(0x9003)!.Value));
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task GpsIsRemovedEvenWhenTheOriginalIsPassedThrough()
    {
        var folder = TestImages.Folder("GpsPass");
        var path = TestImages.WriteJpeg(Path.Combine(folder, "tiny.jpg"), TestImages.Photo(240, 160), 0.2, TestImages.GpsExif());
        var output = await TestImages.Compress(path, Goal.Auto);
        Assert.True(output.IsPassThrough);
        var exif = ExifCodec.Parse(JpegFile.Read(output.Data).Exif ?? []);
        Assert.True(exif == null || exif.Gps.Count == 0);
        Directory.Delete(folder, true);
    }

    [Theory]
    [InlineData(Goal.Email5MB)]
    [InlineData(Goal.Portal2MB)]
    public async Task TargetSizeGoalsLandAtOrUnderTheTarget(Goal goal)
    {
        var folder = TestImages.Folder("Target");
        var path = TestImages.WriteJpeg(Path.Combine(folder, "big.jpg"), TestImages.Photo(4000, 3000, noise: 40));
        var target = goal.TargetBytes()!.Value;
        Assert.True(new FileInfo(path).Length > target, "fixture must exceed the target");
        var output = await TestImages.Compress(path, goal);
        Assert.True(output.Data.Length <= target);
        Assert.True(output.Data.Length >= 0.5 * target, $"{output.Data.Length}");
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task ABatchFitsTheEmailBudgetInTotal()
    {
        var folder = TestImages.Folder("Batch");
        var items = new List<IntakeItem>();
        for (var index = 0; index < 3; index++)
        {
            var path = TestImages.WriteJpeg(Path.Combine(folder, $"p{index}.jpg"), TestImages.Photo(3000, 2000, noise: 40, seed: (ulong)(index + 7)));
            items.Add(TestImages.Intake(path));
        }
        Assert.True(items.Sum(i => i.ByteCount) > 5_000_000);
        long total = 0;
        foreach (var job in Job.Batch(items, Goal.Email5MB))
        {
            total += (await new ImageEngine().CompressAsync(job, _ => { }, (_, _) => { }, CancellationToken.None)).Data.Length;
        }
        Assert.True(total <= 5_000_000, $"{total}");
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task PngRoutingInTheEngine()
    {
        var folder = TestImages.Folder("Png");
        var photo = TestImages.WritePng(Path.Combine(folder, "photo.png"), TestImages.Photo(800, 600));
        var alpha = TestImages.WritePng(Path.Combine(folder, "alpha.png"), TestImages.Photo(600, 600, alpha: true));
        var shot = TestImages.WritePng(Path.Combine(folder, "shot.png"), TestImages.Graphic(800, 600));
        Assert.Equal(ImageKind.Jpeg, (await TestImages.Compress(photo, Goal.Auto)).Kind);
        Assert.Equal(ImageKind.Png, (await TestImages.Compress(alpha, Goal.Auto)).Kind);
        Assert.Equal(ImageKind.Png, (await TestImages.Compress(shot, Goal.Messenger)).Kind);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task MessengerCapsTheLongEdgeAt2560()
    {
        var folder = TestImages.Folder("Cap");
        var path = TestImages.WriteJpeg(Path.Combine(folder, "big.jpg"), TestImages.Photo(4000, 3000));
        var image = TestImages.Decode((await TestImages.Compress(path, Goal.Messenger)).Data);
        Assert.Equal(2560, image.Width);
        Assert.Equal(1920, image.Height);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task ExifOrientationIsBakedIntoThePixels()
    {
        var folder = TestImages.Folder("Orientation");
        var path = TestImages.WriteJpeg(Path.Combine(folder, "rotated.jpg"), TestImages.Photo(600, 400), exif: TestImages.OrientationExif(6));
        var output = await TestImages.Compress(path, Goal.Auto);
        var image = TestImages.Decode(output.Data);
        Assert.Equal(400, image.Width);
        Assert.Equal(600, image.Height);
        var exif = ExifCodec.Parse(JpegFile.Read(output.Data).Exif ?? []);
        Assert.True(exif == null || exif.Orientation == 1);
        Directory.Delete(folder, true);
    }

    [Fact]
    public void AnalysisSeparatesPhotosFromGraphicsAndDetectsTransparency()
    {
        Assert.True(ImageAnalysis.Analyze(TestImages.Photo(800, 600)).IsPhotoLike);
        Assert.False(ImageAnalysis.Analyze(TestImages.Graphic(800, 600)).IsPhotoLike);
        Assert.True(ImageAnalysis.Analyze(TestImages.Photo(300, 300, alpha: true)).HasAlpha);
        Assert.False(ImageAnalysis.Analyze(TestImages.Photo(300, 300)).HasAlpha);
    }

    [Fact]
    public async Task CancellationStopsARunningCompression()
    {
        var folder = TestImages.Folder("Cancel");
        var path = TestImages.WriteJpeg(Path.Combine(folder, "p.jpg"), TestImages.Photo(3000, 2000));
        var job = TestImages.JobFor(path, Goal.Auto);
        using var source = new CancellationTokenSource();
        var task = new ImageEngine().CompressAsync(job, _ => { }, (_, _) => { }, source.Token);
        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task VeryLargeImagesAreDecodedWithinThePixelCap()
    {
        var folder = TestImages.Folder("Large");
        var path = TestImages.WriteJpeg(Path.Combine(folder, "big.jpg"), TestImages.Photo(2000, 1500));
        var output = await TestImages.Compress(path, Goal.Auto, engine: new ImageEngine(1_000_000));
        var image = TestImages.Decode(output.Data);
        Assert.True(image.Width * image.Height <= 1_000_000);
        Assert.True(image.Width > 1000);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task SixteenBitPngsAreHandledAndWrittenAsEightBit()
    {
        var folder = TestImages.Folder("Sixteen");
        var path = TestImages.WriteSixteenBitPng(Path.Combine(folder, "deep.png"), TestImages.Photo(800, 600));
        var item = TestImages.Intake(path);
        Assert.True(item.IsReadable);
        var output = await TestImages.Compress(path, Goal.Auto);
        Assert.True(output.Data.Length < item.ByteCount);
        Assert.NotNull(ImageCodec.DecodeBytes(output.Data));
        if (output.Kind == ImageKind.Png) Assert.Equal(8, output.Data[24]);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task AnimatedImagesArePassedThroughUntouched()
    {
        var folder = TestImages.Folder("Animated");
        var path = TestImages.WriteAnimatedPng(Path.Combine(folder, "anim.png"));
        var output = await TestImages.Compress(path, Goal.Auto);
        Assert.Equal(PassThroughReason.Animated, output.PassThrough);
        Assert.Equal(File.ReadAllBytes(path), output.Data);
        Directory.Delete(folder, true);
    }

    [Fact]
    public void DamagedFilesAreMarkedUnreadable()
    {
        var folder = TestImages.Folder("Damaged");
        var path = Path.Combine(folder, "kaputt.jpg");
        File.WriteAllBytes(path, Enumerable.Range(0, 4000).Select(i => (byte)(i * 31)).ToArray());
        Assert.False(TestImages.Intake(path).IsReadable);
        var broken = Path.Combine(folder, "broken.jpg");
        var jpeg = File.ReadAllBytes(TestImages.WriteJpeg(Path.Combine(folder, "ok.jpg"), TestImages.Photo(200, 100)));
        File.WriteAllBytes(broken, jpeg[..20]);
        Assert.False(TestImages.Intake(broken).IsReadable);
        Directory.Delete(folder, true);
    }
}
