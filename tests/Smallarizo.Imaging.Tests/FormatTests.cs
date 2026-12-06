using Smallarizo.Imaging.Svg;

namespace Smallarizo.Imaging.Tests;

public sealed class FormatTests
{
    [Theory]
    [InlineData(ImageKind.Jpeg)]
    [InlineData(ImageKind.Png)]
    [InlineData(ImageKind.Webp)]
    [InlineData(ImageKind.Tiff)]
    [InlineData(ImageKind.Bmp)]
    [InlineData(ImageKind.Gif)]
    public void EncodedImagesDecodeBackToTheSameSizeAndContent(ImageKind kind)
    {
        var image = kind == ImageKind.Gif ? TestImages.Graphic(320, 200) : TestImages.Photo(320, 200);
        var data = ImageCodec.Encode(image, kind, 0.95, EncodeMetadata.None);
        Assert.Equal(kind, ImageKindExtensions.Sniff(data[..Math.Min(512, data.Length)]));
        var back = TestImages.Decode(data);
        Assert.Equal(320, back.Width);
        Assert.Equal(200, back.Height);
        Assert.True(TestImages.Ssim(image, back) > (kind == ImageKind.Gif ? 0.9 : 0.97));
    }

    [Fact]
    public void WebpLosslessKeepsTransparency()
    {
        var image = TestImages.Graphic(200, 100, alpha: true);
        var back = TestImages.Decode(ImageCodec.EncodeWebp(image, 1, lossless: true));
        Assert.True(back.HasTransparency);
        Assert.Equal(image.Pixels, back.Pixels);
    }

    [Fact]
    public void GrayImagesBecomeGrayscaleJpegs()
    {
        var image = TestImages.Photo(200, 100);
        for (var i = 0; i < image.Pixels.Length; i += 4) image.Pixels[i + 1] = image.Pixels[i + 2] = image.Pixels[i];
        var data = ImageCodec.EncodeJpeg(image, 0.9, null);
        var color = ImageCodec.EncodeJpeg(TestImages.Photo(200, 100), 0.9, null);
        Assert.True(data.Length < color.Length);
        Assert.True(TestImages.Ssim(image, TestImages.Decode(data)) > 0.95);
    }

    [Fact]
    public async Task WebpStaysWebpForAutomaticAndBecomesJpegForSharing()
    {
        var folder = TestImages.Folder("Webp");
        var path = Path.Combine(folder, "photo.webp");
        File.WriteAllBytes(path, ImageCodec.EncodeWebp(TestImages.Photo(1600, 1200), 1));
        var auto = await TestImages.Compress(path, Goal.Auto);
        Assert.True(auto.Kind == ImageKind.Webp || auto.IsPassThrough);
        Assert.True(auto.Data.Length <= new FileInfo(path).Length);
        Assert.Equal(ImageKind.Jpeg, (await TestImages.Compress(path, Goal.Messenger)).Kind);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task WebpTakesPartInTheTargetSizeSearch()
    {
        var folder = TestImages.Folder("WebpTarget");
        var path = Path.Combine(folder, "big.webp");
        File.WriteAllBytes(path, ImageCodec.EncodeWebp(TestImages.Photo(4000, 3000, noise: 40), 1));
        Assert.True(new FileInfo(path).Length > 400_000);
        var output = await TestImages.Compress(path, Goal.CustomSize, 400_000);
        Assert.Equal(ImageKind.Webp, output.Kind);
        Assert.True(output.Data.Length <= 400_000);
        Directory.Delete(folder, true);
    }

    [Fact]
    public void OxipngNeverMakesAPngLargerAndKeepsThePixels()
    {
        foreach (var image in new[] { TestImages.Graphic(800, 600), TestImages.Photo(300, 200, alpha: true) })
        {
            var png = ImageCodec.Encode(image, ImageKind.Png, null, EncodeMetadata.None);
            var optimised = ImageCodec.Oxipng(png);
            Assert.True(optimised.Length <= png.Length);
            Assert.Equal(TestImages.Decode(png).Pixels, TestImages.Decode(optimised).Pixels);
        }
        byte[] junk = [1, 2, 3, 4];
        Assert.Equal(junk, ImageCodec.Oxipng(junk));
    }

    [Fact]
    public async Task TiffAndBmpPhotosBecomeMuchSmallerJpegs()
    {
        var folder = TestImages.Folder("Tiff");
        foreach (var (name, kind) in new[] { ("p.tiff", ImageKind.Tiff), ("p.bmp", ImageKind.Bmp) })
        {
            var path = TestImages.Write(Path.Combine(folder, name), TestImages.Photo(800, 600), kind);
            var output = await TestImages.Compress(path, Goal.Auto);
            Assert.Equal(ImageKind.Jpeg, output.Kind);
            Assert.True(output.Data.Length * 3 < new FileInfo(path).Length);
        }
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task TransparencyIsNeverLostAndStillGifsBecomePng()
    {
        var folder = TestImages.Folder("Alpha");
        var alpha = TestImages.WritePng(Path.Combine(folder, "alpha.png"), TestImages.Graphic(900, 600, alpha: true));
        var output = await TestImages.Compress(alpha, Goal.Auto);
        Assert.Equal(ImageKind.Png, output.Kind);
        Assert.True(output.Data.Length < new FileInfo(alpha).Length);
        Assert.True(TestImages.Decode(output.Data).HasTransparency);
        var gif = TestImages.Write(Path.Combine(folder, "still.gif"), TestImages.Graphic(400, 300), ImageKind.Gif);
        var gifOutput = await TestImages.Compress(gif, Goal.Auto);
        Assert.True(gifOutput.Kind == ImageKind.Png || gifOutput.IsPassThrough);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task KeepOriginalFormatKeepsTiffAndPng()
    {
        var folder = TestImages.Folder("Keep");
        var tiff = TestImages.Write(Path.Combine(folder, "p.tiff"), TestImages.Photo(600, 400), ImageKind.Tiff);
        var kept = await TestImages.Compress(tiff, Goal.Auto, preference: OutputPreference.KeepOriginal);
        Assert.True(kept.Kind == ImageKind.Tiff || kept.PassThrough == PassThroughReason.AlreadyOptimal);
        var png = TestImages.WritePng(Path.Combine(folder, "p.png"), TestImages.Photo(600, 400));
        var pngKept = await TestImages.Compress(png, Goal.Auto, preference: OutputPreference.KeepOriginal);
        Assert.True(pngKept.Kind == ImageKind.Png || pngKept.PassThrough == PassThroughReason.AlreadyOptimal);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task WebpPreferenceChoosesTheSmallerFileWithANote()
    {
        var folder = TestImages.Folder("WebpPref");
        var shot = TestImages.WritePng(Path.Combine(folder, "s.png"), TestImages.UiScreenshot(1440, 900));
        var webp = await TestImages.Compress(shot, Goal.Auto, preference: OutputPreference.Webp);
        Assert.Equal(ImageKind.Webp, webp.Kind);
        Assert.True(webp.Data.Length < (await TestImages.Compress(shot, Goal.Auto)).Data.Length);
        var noisy = TestImages.WriteJpeg(Path.Combine(folder, "n.jpg"), TestImages.Photo(1600, 1200, noise: 8));
        var automatic = await TestImages.Compress(noisy, Goal.Auto);
        var preferred = await TestImages.Compress(noisy, Goal.Auto, preference: OutputPreference.Webp);
        Assert.True(preferred.Data.Length <= automatic.Data.Length || preferred.Kind == ImageKind.Webp);
        if (preferred.Kind == ImageKind.Jpeg) Assert.Contains(ResultNote.WebpWouldBeLarger, preferred.Notes);
        Assert.Equal(ImageKind.Jpeg, (await TestImages.Compress(noisy, Goal.Email5MB, preference: OutputPreference.Webp)).Kind);
        Directory.Delete(folder, true);
    }
}

public sealed class QualityTransparencyTests
{
    [Fact]
    public async Task AtMostReturnsTheAutomaticQualityWhenItFits()
    {
        var folder = TestImages.Folder("AtMost");
        var path = TestImages.WriteJpeg(Path.Combine(folder, "p.jpg"), TestImages.Photo(2400, 1600, noise: 5));
        var automatic = await TestImages.Compress(path, Goal.Auto);
        var target = await TestImages.Compress(path, Goal.CustomSize, automatic.Data.Length * 4L);
        Assert.True(target.Data.Length <= automatic.Data.Length + automatic.Data.Length / 50);
        Assert.Equal(QualityLevel.NoVisibleDifference, target.Level);
        Assert.Null(target.Alternative);
        Assert.False(target.MissedTarget);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task TightTargetIsHonestlyLabelledAndKeepsTheAutomaticAlternative()
    {
        var folder = TestImages.Folder("Tight");
        var path = TestImages.WriteJpeg(Path.Combine(folder, "p.jpg"), TestImages.Photo(2400, 1600, noise: 5));
        var automatic = await TestImages.Compress(path, Goal.Auto);
        var budget = automatic.Data.Length / 4;
        var output = await TestImages.Compress(path, Goal.CustomSize, budget);
        Assert.True(output.Data.Length <= budget);
        Assert.True(output.Level?.SacrificesQuality());
        var alternative = output.Alternative!;
        Assert.True(alternative.Data.Length > output.Data.Length);
        Assert.False(alternative.Level.SacrificesQuality());
        Assert.True(Math.Abs(alternative.Data.Length - automatic.Data.Length) <= automatic.Data.Length / 20);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task AutomaticAndSmallestCarryAQualityLevel()
    {
        var folder = TestImages.Folder("Levels");
        var path = TestImages.WriteJpeg(Path.Combine(folder, "p.jpg"), TestImages.Photo(3000, 2000, noise: 5));
        Assert.Equal(QualityLevel.NoVisibleDifference, (await TestImages.Compress(path, Goal.Auto)).Level);
        Assert.True((await TestImages.Compress(path, Goal.Smallest)).Level?.SacrificesQuality());
        Assert.Equal(QualityLevel.Lossless, new CompressionOutput([], ImageKind.Png, PassThroughReason.AlreadyOptimal).Level);
        Directory.Delete(folder, true);
    }
}

public sealed class SvgTests
{
    const string EditorExport = """
        <?xml version="1.0" encoding="UTF-8" standalone="no"?>
        <!-- Created with Inkscape (http://www.inkscape.org/) -->
        <svg xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape"
             xmlns:sodipodi="http://sodipodi.sourceforge.net/DTD/sodipodi-0.dtd" width="200" height="200" viewBox="0 0 200 200"
             inkscape:version="1.3" sodipodi:docname="logo.svg">
          <sodipodi:namedview id="namedview1" pagecolor="#ffffff" inkscape:zoom="1.2345678"/>
          <metadata><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description/></rdf:RDF></metadata>
          <defs id="defs1">
            <linearGradient id="g1" x1="0.000000" y1="0.000000" x2="200.000000" y2="200.000000" gradientUnits="userSpaceOnUse">
              <stop offset="0.000000" stop-color="#3A7BFD"/>
              <stop offset="1.000000" stop-color="#6B3FE0"/>
            </linearGradient>
          </defs>
          <g inkscape:label="Ebene 1" inkscape:groupmode="layer" id="layer1">
            <!-- Hintergrund -->
            <rect x="10.000000001" y="10.000000001" width="180.00000002" height="180.00000002" rx="40.123456789" fill="url(#g1)"/>
            <path d="M 60.123456789,50.987654321 L 140.111111111,50.222222222 L 140.333333333,150.444444444 L 60.555555555,150.666666666 Z"
                  fill="#ffffff" stroke="#1a1050" stroke-width="2.000000000"/>
            <circle cx="100.000000001" cy="100.000000001" r="20.123456789" fill="#6B3FE0" opacity="0.500000000"/>
            <text x="100" y="190" font-size="12">  Smallarizo  </text>
          </g>
        </svg>
        """;

    static byte[] Utf8(string text) => System.Text.Encoding.UTF8.GetBytes(text);

    [Fact]
    public void EditorDataCommentsAndLongNumbersGo()
    {
        var original = Utf8(EditorExport);
        var minified = SvgMinifier.Minify(original)!;
        var text = System.Text.Encoding.UTF8.GetString(minified);
        Assert.True(minified.Length * 10 < original.Length * 7, $"{minified.Length} of {original.Length}");
        Assert.DoesNotContain("inkscape", text);
        Assert.DoesNotContain("sodipodi", text);
        Assert.DoesNotContain("<!--", text);
        Assert.DoesNotContain("metadata", text);
        Assert.Contains("id=\"g1\"", text);
        Assert.Contains("url(#g1)", text);
        Assert.Contains("  Smallarizo  ", text);
        var similarity = SvgEngine.Similarity(original, minified);
        Assert.NotNull(similarity);
        Assert.True(similarity >= SvgEngine.RequiredSimilarity, $"{similarity}");
    }

    [Fact]
    public void NumbersAreShortenedAndArcPathsStayUntouched()
    {
        Assert.Equal("M 60.12,50.99 L .5 -.25", SvgMinifier.Shorten("M 60.123456789,50.987654321 L 0.5 -0.25", 2));
        var arc = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 100 100\"><path d=\"M10 10 a25 25 0 01 50.123456 50\"/></svg>";
        Assert.Contains("a25 25 0 01 50.123456 50", System.Text.Encoding.UTF8.GetString(SvgMinifier.Minify(Utf8(arc))!));
    }

    [Fact]
    public async Task TheEngineKeepsTheOriginalWhenNothingCanBeSaved()
    {
        var folder = TestImages.Folder("Svg");
        var tight = Path.Combine(folder, "tight.svg");
        File.WriteAllText(tight, "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 1 1\"><rect width=\"1\" height=\"1\"/></svg>");
        var item = TestImages.Intake(tight);
        Assert.Equal(ImageKind.Svg, item.Kind);
        var output = await new SvgEngine().CompressAsync(Job.Batch([item], Goal.Auto)[0], _ => { }, (_, _) => { }, CancellationToken.None);
        Assert.Equal(PassThroughReason.AlreadyOptimal, output.PassThrough);
        var export = Path.Combine(folder, "export.svg");
        File.WriteAllText(export, EditorExport);
        var exportItem = TestImages.Intake(export);
        var cleaned = await new SvgEngine().CompressAsync(Job.Batch([exportItem], Goal.Auto)[0], _ => { }, (_, _) => { }, CancellationToken.None);
        Assert.Null(cleaned.PassThrough);
        Assert.Equal(ImageKind.Svg, cleaned.Kind);
        Assert.True(cleaned.Data.Length < exportItem.ByteCount);
        Directory.Delete(folder, true);
    }

    [Fact]
    public void ScaledRelativePathsStayPixelIdentical()
    {
        var paths = new System.Text.StringBuilder();
        for (var i = 0; i < 20; i++)
        {
            var x = (10.123456 + i * 3.987654).ToString(System.Globalization.CultureInfo.InvariantCulture);
            paths.Append($"<path d=\"m {x},950.362183 c 1.234567,2.345678 3.456789,-1.234567 5.678901,0.987654 l 2.111111,4.222222 z\" style=\"fill:#6b3fe0\"/>");
        }
        var svg = $"""
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" width="100" height="145">
              <g inkscape:label="Layer 1" transform="translate(0,-907.36218)">
                <g transform="matrix(2.7478422,0,0,2.7478422,70.700738,-1605.1298)">{paths}</g>
              </g>
            </svg>
            """;
        var original = Utf8(svg);
        var minified = SvgMinifier.Minify(original)!;
        Assert.Contains("matrix(2.7478422,0,0,2.7478422,70.700738,-1605.1298)", System.Text.Encoding.UTF8.GetString(minified));
        Assert.True(minified.Length < original.Length);
        Assert.True(SvgEngine.Similarity(original, minified) >= SvgEngine.RequiredSimilarity);
    }

    [Fact]
    public void DifferentDrawingsAreNotSimilar()
    {
        var a = Utf8("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"5\"/></svg>");
        var b = Utf8("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect width=\"5\" height=\"10\"/></svg>");
        Assert.True(SvgEngine.Similarity(a, b) < SvgEngine.RequiredSimilarity);
        Assert.Null(SvgEngine.Render(Utf8("<!DOCTYPE svg [<!ENTITY x \"y\">]><svg/>")));
    }
}
