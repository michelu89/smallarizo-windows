namespace Smallarizo.Imaging.Tests;

public sealed class ImageEngineEncoderTests
{
    [Fact]
    public async Task MissedBudgetOffersTheGuardedResultAsAlternative()
    {
        var folder = TestImages.Folder("EncoderBudget");
        var path = TestImages.WriteJpeg(Path.Combine(folder, "photo.jpg"), TestImages.Photo(400, 300));
        var job = TestImages.JobFor(path, Goal.Auto) with { OriginalBytes = 1_000_000, ByteBudget = 30_000 };
        var engine = new ImageEngine { Codec = new TargetSizeSearchTests.SizeModelCodec(0.5) };

        var output = await engine.CompressAsync(job, _ => { }, (_, _) => { }, CancellationToken.None);

        Assert.True(output.Data.Length <= 30_000);
        Assert.False(output.MissedTarget);
        Assert.NotNull(output.Alternative);
        Assert.True(output.Alternative.Data.Length > output.Data.Length);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task ResultsNotSmallerThanTheOriginalPassThrough()
    {
        var folder = TestImages.Folder("EncoderPassThrough");
        var path = TestImages.WriteJpeg(Path.Combine(folder, "photo.jpg"), TestImages.Photo(400, 300));
        var job = TestImages.JobFor(path, Goal.Auto) with { OriginalBytes = 10 };
        var engine = new ImageEngine { Codec = new TargetSizeSearchTests.SizeModelCodec(0.5) };

        var output = await engine.CompressAsync(job, _ => { }, (_, _) => { }, CancellationToken.None);

        Assert.Equal(PassThroughReason.AlreadyOptimal, output.PassThrough);
        Directory.Delete(folder, true);
    }

    [Fact]
    public void PalettePngKeepsAWideGamutProfile()
    {
        var icc = new byte[200];
        var quantized = PaletteQuantizer.Quantize(TestImages.Graphic(64, 64));

        var png = IndexedPng.Encode(quantized, null, icc);

        Assert.True(HasChunk(png, "iCCP"));
        Assert.False(HasChunk(png, "sRGB"));
        Assert.True(HasChunk(IndexedPng.Encode(quantized), "sRGB"));
    }

    static bool HasChunk(byte[] png, string type)
    {
        var at = 8;
        while (at + 8 <= png.Length)
        {
            var length = (png[at] << 24) | (png[at + 1] << 16) | (png[at + 2] << 8) | png[at + 3];
            if (System.Text.Encoding.ASCII.GetString(png, at + 4, 4) == type) return true;
            at += 12 + length;
        }
        return false;
    }
}
