using Smallarizo.Imaging.Metadata;
using Smallarizo.Imaging.Tests;

namespace Smallarizo.Sessions.Tests;

public sealed class OriginalPrivacyTests : IDisposable
{
    readonly string folder = Path.Combine(Path.GetTempPath(), "smz-privacy-tests", Guid.NewGuid().ToString());

    public OriginalPrivacyTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(folder, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    [Fact]
    public async Task OriginalKeptBecauseNothingGotSmallerHasNoGps()
    {
        var photo = TestImages.WriteJpeg(Path.Combine(folder, "gps.jpg"), TestImages.Photo(240, 160), 0.2, TestImages.GpsExif());
        var session = new Session(new TestSettings(), new SessionServices
        {
            Engines = () => [new InflatingEngine()],
            Results = new ResultStore(Path.Combine(folder, "results")),
            History = new HistoryStore(Path.Combine(folder, "history.json")),
            HasRoom = _ => true,
            EnforceSizeCap = _ => { },
            EnsureLocal = (_, _) => Task.CompletedTask,
        });

        session.Start(new[] { photo }, Goal.Auto);
        await session.WhenSettled();

        var result = Assert.Single(session.Results);
        Assert.NotNull(result.PassThrough);
        var exif = ExifCodec.Parse(JpegFile.Read(File.ReadAllBytes(result.OutputPath)).Exif ?? []);
        Assert.True(exif == null || exif.Gps.Count == 0);
    }

    sealed class InflatingEngine : ICompressionEngine
    {
        public bool Supports(ImageKind kind) => kind.IsRaster();

        public async Task<CompressionOutput> CompressAsync(Job job, Action<double> progress, Action<int, int> pages, CancellationToken cancellation)
        {
            var data = await File.ReadAllBytesAsync(job.SourcePath, cancellation);
            return new CompressionOutput([.. data, .. new byte[1000]], ImageKind.Jpeg, level: QualityLevel.NoVisibleDifference);
        }
    }
}
