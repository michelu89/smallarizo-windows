using Smallarizo.Imaging.Metadata;

namespace Smallarizo.Imaging.Tests;

public sealed class ScreenshotTests
{
    [Fact]
    public void ScreenshotMetadataAndDisplaySizesAreRecognised()
    {
        var retina = ScreenshotClassifier.ScreenshotTraits(144, "Screenshot", 2880, 1800, ImageKind.Png, false);
        Assert.True(retina.IsScreenshot && retina.IsRetina);
        var bySize = ScreenshotClassifier.ScreenshotTraits(null, "", 1920, 1080, ImageKind.Png, false);
        Assert.True(bySize.IsScreenshot && !bySize.IsRetina);
        var photo = ScreenshotClassifier.ScreenshotTraits(null, "", 4000, 3000, ImageKind.Jpeg, false);
        Assert.False(photo.IsScreenshot);
        var german = ScreenshotClassifier.ScreenshotTraits(null, "Bildschirmfoto", 1000, 700, ImageKind.Jpeg, false);
        Assert.True(german.IsScreenshot);
        var folder = ScreenshotClassifier.ScreenshotTraits(null, "", 1234, 777, ImageKind.Png, true);
        Assert.True(folder.IsScreenshot);
        Assert.True(ScreenshotClassifier.IsInScreenshotFolder(@"C:\Users\a\Pictures\Screenshots\Screenshot 2026-11-01 101010.png"));
        Assert.False(ScreenshotClassifier.IsInScreenshotFolder(@"C:\Users\a\Pictures\Urlaub\IMG_1.png"));
    }

    [Fact]
    public void ClassifierSeparatesUiTextFromPhotos()
    {
        Assert.Equal(ContentClass.UiText, ScreenshotClassifier.Classify(TestImages.UiScreenshot()).Content);
        Assert.Equal(ContentClass.UiText, ScreenshotClassifier.Classify(TestImages.Graphic(800, 600)).Content);
        Assert.Equal(ContentClass.PhotoLike, ScreenshotClassifier.Classify(TestImages.Photo(1200, 800)).Content);
    }

    [Fact]
    public async Task AUiScreenshotGetsClearlySmallerWithSharpText()
    {
        var folder = TestImages.Folder("Shot");
        var path = TestImages.WriteRetinaScreenshot(Path.Combine(folder, "Bildschirmfoto.png"), TestImages.UiScreenshot());
        var original = new FileInfo(path).Length;
        var output = await TestImages.Compress(path, Goal.Auto);
        Assert.Equal(ImageKind.Png, output.Kind);
        Assert.True(output.Data.Length < 0.6 * original, $"{output.Data.Length} of {original}");
        var source = TestImages.Decode(File.ReadAllBytes(path));
        var result = TestImages.Decode(output.Data);
        Assert.Equal(source.Width, result.Width);
        var ssim = TestImages.Ssim(TestImages.Crop(source, 600, 300, 900, 500), TestImages.Crop(result, 600, 300, 900, 500));
        Assert.True(ssim >= 0.98, $"{ssim}");
        Assert.Equal(144, Math.Round(PngFile.Read(output.Data).Dpi ?? 0));
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task MessengerScalesARetinaScreenshotToOneX()
    {
        var folder = TestImages.Folder("Retina");
        var path = TestImages.WriteRetinaScreenshot(Path.Combine(folder, "Bildschirmfoto.png"), TestImages.UiScreenshot());
        var image = TestImages.Decode((await TestImages.Compress(path, Goal.Messenger)).Data);
        Assert.Equal(1440, image.Width);
        Assert.Equal(900, image.Height);
        Assert.Equal(2880, TestImages.Decode((await TestImages.Compress(path, Goal.Email5MB)).Data).Width);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task PortalTargetIsReachedForALargeScreenshot()
    {
        var folder = TestImages.Folder("Portal");
        var path = TestImages.WriteRetinaScreenshot(Path.Combine(folder, "big.png"), TestImages.UiScreenshot(5120, 2880, photoInset: true));
        Assert.True(new FileInfo(path).Length > 2_000_000, $"fixture is {new FileInfo(path).Length}");
        var output = await TestImages.Compress(path, Goal.Portal2MB);
        Assert.True(output.Data.Length <= 2_000_000);
        Directory.Delete(folder, true);
    }

    [Fact]
    public void PalettePngRoundTripsColoursAndAlpha()
    {
        var pixels = new byte[64 * 32 * 4];
        for (var y = 0; y < 32; y++)
        {
            for (var x = 0; x < 64; x++)
            {
                var i = (y * 64 + x) * 4;
                pixels[i] = (byte)((x * 4) & 0xC0);
                pixels[i + 1] = (byte)((y * 8) & 0xC0);
                pixels[i + 2] = 200;
                pixels[i + 3] = x < 8 ? (byte)0 : x < 16 ? (byte)128 : (byte)255;
            }
        }
        var quantized = PaletteQuantizer.Quantize(new RgbaImage(64, 32, pixels));
        Assert.True(quantized.IsExact);
        var back = TestImages.Decode(IndexedPng.Encode(quantized));
        for (var i = 0; i < pixels.Length; i += 4)
        {
            Assert.Equal(pixels[i + 3], back.Pixels[i + 3]);
            if (pixels[i + 3] == 255)
            {
                Assert.Equal(pixels[i], back.Pixels[i]);
                Assert.Equal(pixels[i + 1], back.Pixels[i + 1]);
                Assert.Equal(pixels[i + 2], back.Pixels[i + 2]);
            }
        }
    }

    [Fact]
    public void ManyColourImagesAreReducedTo256ColoursAndKeepAlpha()
    {
        var quantized = PaletteQuantizer.Quantize(TestImages.Photo(300, 300, alpha: true, noise: 4));
        Assert.False(quantized.IsExact);
        Assert.True(quantized.Palette.Length <= 256);
        var back = TestImages.Decode(IndexedPng.Encode(quantized));
        Assert.True(back.HasTransparency);
        Assert.Equal(0, back.Pixels[3]);
    }

    [Fact]
    public void GradientsAreNotPalettisedWhenThePaletteLooksWorse()
    {
        var gradient = TestImages.Photo(600, 400, noise: 0);
        var reference = QualityGuard.Reference(gradient.Pixels, gradient.Width, gradient.Height, gradient.Stride);
        Assert.Null(NativeRasterCodec.PaletteCandidate(gradient, EncodeMetadata.None, reference, 0.9999));
    }
}

public sealed class MetadataTests
{
    [Fact]
    public void ExifRoundTripsAndReencodeDropsPrivateData()
    {
        var exif = ExifCodec.Parse(TestImages.GpsExif(6))!;
        Assert.Equal(6, exif.Orientation);
        Assert.NotEmpty(exif.Gps);
        Assert.True(ExifCodec.HasPrivateData(exif));
        var reencoded = ExifCodec.Parse(ExifCodec.ForReencode(exif, 72)!)!;
        Assert.Equal(1, reencoded.Orientation);
        Assert.Empty(reencoded.Gps);
        Assert.Null(reencoded.Find(Tags.BodySerialNumber));
        Assert.NotNull(reencoded.Find(0x010F));
        Assert.NotNull(reencoded.Find(0x9003));
        Assert.NotNull(reencoded.Find(Tags.XResolution));
        Assert.False(ExifCodec.HasPrivateData(reencoded));
        var stripped = ExifCodec.Parse(ExifCodec.Stripped(exif)!)!;
        Assert.Equal(6, stripped.Orientation);
        Assert.Empty(stripped.Gps);
    }

    [Fact]
    public void BigEndianExifIsRead()
    {
        byte[] tiff =
        [
            (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8,
            0, 1,
            0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 8, 0, 0,
            0, 0, 0, 0,
        ];
        Assert.Equal(8, ExifCodec.Parse(tiff)!.Orientation);
        Assert.Null(ExifCodec.Parse([1, 2, 3]));
    }

    [Fact]
    public void JpegEmbedAndStripKeepThePixels()
    {
        var jpeg = ImageCodec.EncodeJpeg(TestImages.Photo(200, 100), 0.9, null);
        var embedded = JpegFile.Embed(jpeg, TestImages.GpsExif(), null, 300);
        var read = JpegFile.Read(embedded);
        Assert.NotNull(read.Exif);
        Assert.Equal(300, Math.Round(read.Dpi ?? 0));
        var stripped = JpegFile.StripPrivate(embedded)!;
        Assert.Empty(ExifCodec.Parse(JpegFile.Read(stripped).Exif!)!.Gps);
        Assert.Equal(TestImages.Decode(jpeg).Pixels, TestImages.Decode(stripped).Pixels);
    }

    [Fact]
    public void PngMetadataIsReadAndStripped()
    {
        var png = PngWriter.Encode(TestImages.Photo(64, 64), null, 144, TestImages.GpsExif());
        var read = PngFile.Read(png);
        Assert.Equal(144, Math.Round(read.Dpi ?? 0));
        Assert.NotEmpty(ExifCodec.Parse(read.Exif!)!.Gps);
        var stripped = PngFile.StripPrivate(png)!;
        Assert.Empty(ExifCodec.Parse(PngFile.Read(stripped).Exif!)!.Gps);
        Assert.Equal(TestImages.Decode(png).Pixels, TestImages.Decode(stripped).Pixels);
    }

    [Fact]
    public void OrientationTransformsMatchTheExifDefinition()
    {
        var image = new RgbaImage(2, 1, [1, 0, 0, 255, 2, 0, 0, 255]);
        var rotated = image.Oriented(6);
        Assert.Equal(1, rotated.Width);
        Assert.Equal(2, rotated.Height);
        Assert.Equal(1, rotated.Pixels[0]);
        Assert.Equal(2, rotated.Pixels[4]);
        var mirrored = image.Oriented(2);
        Assert.Equal(2, mirrored.Pixels[0]);
        var flipped = image.Oriented(8);
        Assert.Equal(2, flipped.Pixels[0]);
    }

    [Fact]
    public void SrgbProfilesAreRecognised()
    {
        Assert.False(IccProfile.IsSrgb(new byte[200]));
    }
}
