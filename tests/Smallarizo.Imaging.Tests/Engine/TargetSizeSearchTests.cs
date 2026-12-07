namespace Smallarizo.Imaging.Tests;

public sealed class TargetSizeSearchTests
{
    internal sealed class SizeModelCodec(double bytesPerPixel) : IRasterCodec
    {
        public List<(int Width, double? Dpi)> Encoded { get; } = [];

        public RgbaImage Render(RgbaImage image, double scale, bool flattenAlpha)
        {
            var width = Math.Max(1, (int)Math.Round(image.Width * scale));
            var height = Math.Max(1, (int)Math.Round(image.Height * scale));
            return new RgbaImage(width, height, new byte[width * height * 4]);
        }

        public byte[] Encode(RgbaImage image, ImageKind kind, double? quality, EncodeMetadata metadata)
        {
            lock (Encoded) Encoded.Add((image.Width, metadata.Dpi));
            var data = new byte[Math.Max(1, (int)(image.Width * image.Height * (quality ?? 1) * bytesPerPixel))];
            data[0] = (byte)Math.Round((quality ?? 1) * 100);
            return data;
        }

        public Candidate Lossless(RgbaImage image, EncodeSettings settings, LumaPlane? reference, double threshold) =>
            new(Encode(image, settings.Kind, null, settings.Metadata), null, 1, 1);

        public byte[] Finish(byte[] data, ImageKind kind) => data;

        public double? Measure(LumaPlane reference, byte[] data) => 0.9 + data[0] / 1000.0;
    }

    static readonly RgbaImage Source = new(1000, 1000, new byte[1000 * 1000 * 4]);

    static Task<Candidate?> Search(IRasterCodec codec, long budget, double? cap = null, ImageKind kind = ImageKind.Jpeg) =>
        TargetSizeSearch.Run(Source, new EncodeSettings(kind, false, EncodeMetadata.None), budget, cap, _ => { }, CancellationToken.None, codec);

    [Fact]
    public async Task LossySearchLandsJustBelowTheBudget()
    {
        var found = await Search(new SizeModelCodec(0.5), 100_000);

        Assert.NotNull(found);
        Assert.InRange(found.Data.Length, 90_000, 100_000);
        Assert.True(found.Scale < 1);
    }

    [Fact]
    public async Task QualityCapIsNeverExceeded()
    {
        var found = await Search(new SizeModelCodec(0.5), 400_000, cap: 0.6);

        Assert.NotNull(found);
        Assert.True(found.Quality <= 0.6);
        Assert.True(found.Data.Length <= 400_000);
    }

    [Fact]
    public async Task LosslessSearchScalesDownUntilItFits()
    {
        var found = await Search(new SizeModelCodec(2), 200_000, kind: ImageKind.Gif);

        Assert.NotNull(found);
        Assert.True(found.Data.Length <= 200_000);
        Assert.Null(found.Quality);
    }

    [Fact]
    public async Task ScaledLossyCandidatesKeepThePrintSize()
    {
        var codec = new SizeModelCodec(0.5);
        await TargetSizeSearch.Run(Source, new EncodeSettings(ImageKind.Jpeg, false, EncodeMetadata.None with { Dpi = 300 }), 100_000, null, _ => { },
            CancellationToken.None, codec);

        var scaled = codec.Encoded.Where(e => e.Width < 1000).ToList();
        Assert.NotEmpty(scaled);
        Assert.All(scaled, e => Assert.InRange(e.Dpi!.Value, 300.0 * e.Width / 1000 - 1, 300.0 * e.Width / 1000 + 1));
    }
}
