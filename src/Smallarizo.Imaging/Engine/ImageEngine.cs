using Smallarizo.Core;
using Smallarizo.Imaging.Metadata;

namespace Smallarizo.Imaging;

public sealed class ImageEngine(long maxDecodePixels = JobScheduler.MaxDecodedPixels) : ICompressionEngine
{
    static readonly (double Lower, double Upper) GuardQualityRange = (0.30, 0.95);
    const int GuardIterations = 6;

    readonly long maxDecodePixels = Math.Max(maxDecodePixels, 1);

    internal IRasterCodec Codec { get; init; } = NativeRasterCodec.Instance;

    sealed record Encoded(byte[] Data, ImageKind Kind, double? Quality, double? Ssim, QualityLevel? Level, bool MissedTarget = false,
        QualityAlternative? Alternative = null);

    public bool Supports(ImageKind kind) => kind.IsRaster();

    public async Task<CompressionOutput> CompressAsync(Job job, Action<double> progress, Action<int, int> pages, CancellationToken cancellation)
    {
        progress(0.02);
        var source = await Task.Run(() => ImageCodec.Open(job.SourcePath, job.Kind), cancellation).ConfigureAwait(false);
        if (source.Frames > 1)
        {
            var kept = await OriginalPassThrough.Instance.Keep(job, job.Kind == ImageKind.Tiff ? PassThroughReason.MultiPage : PassThroughReason.Animated)
                .ConfigureAwait(false);
            progress(1);
            return kept;
        }
        var (decoded, icc) = await Task.Run(() => ImageCodec.Decode(source, DecodeCap(source, job.Goal), false), cancellation).ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        progress(0.08);
        var loaded = new Loaded(source, decoded, icc, Traits(decoded, source, job.Kind));

        if (!CodecCapabilities.Formats.TriesWebp(job.Goal, job.OutputPreference)) return await CompressPlanned(job, loaded, progress, cancellation).ConfigureAwait(false);
        var webp = await CompressPlanned(job, loaded, f => progress(f * 0.5), cancellation).ConfigureAwait(false);
        var regular = await CompressPlanned(job.WithPreference(OutputPreference.Automatic), loaded, f => progress(0.5 + f * 0.5), cancellation)
            .ConfigureAwait(false);
        if (webp.Kind != ImageKind.Webp || regular.Kind == ImageKind.Webp || regular.PassThrough != null || regular.Data.Length >= webp.Data.Length)
        {
            return webp;
        }
        var notes = new HashSet<ResultNote>(regular.Notes) { ResultNote.WebpWouldBeLarger };
        return new CompressionOutput(regular.Data, regular.Kind, regular.PassThrough, regular.Quality, regular.Ssim, regular.MissedTarget, notes,
            regular.Level, regular.Alternative);
    }

    sealed record Loaded(SourceImage Source, RgbaImage Decoded, byte[]? Icc, ImageTraits Traits);

    async Task<CompressionOutput> CompressPlanned(Job job, Loaded loaded, Action<double> progress, CancellationToken cancellation)
    {
        var (source, decoded, icc, traits) = loaded;
        progress(0.08);
        var plan = CodecCapabilities.Formats.Plan(job.Kind, job.Goal, traits, job.OutputPreference);
        if (CodecCapabilities.Formats.KeepsOriginal(job.Kind, plan)) return await PassThrough(job).ConfigureAwait(false);

        var working = plan.DownscaleRetina ? HalvedForRetina(decoded, source.LongEdge) : decoded;
        var toSrgb = job.Goal.ConvertsToSrgb() || plan.Kind == ImageKind.Webp;
        if (toSrgb && icc != null)
        {
            working = await Task.Run(() => Wic.ToSrgb(working, icc), cancellation).ConfigureAwait(false);
            icc = null;
        }
        var flatten = plan.Kind == ImageKind.Jpeg && traits.HasAlpha;
        var baseImage = flatten ? working.FlattenedOnWhite() : working;

        var finalLongEdge = baseImage.LongEdge;
        var settings = Settings(plan, source, icc, (double)finalLongEdge / source.LongEdge);
        var wasResized = finalLongEdge < source.LongEdge;
        progress(0.15);

        var encoded = job.ByteBudget is { } budget && budget < job.OriginalBytes
            ? await AtMost(budget, job, baseImage, working, settings, plan, wasResized, progress, cancellation).ConfigureAwait(false)
            : await Guarded(baseImage, working, settings, job.Goal.MinimumSsim(), plan, wasResized, f => progress(0.15 + 0.80 * f), cancellation)
                .ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        progress(1);
        if (encoded == null) return await PassThrough(job).ConfigureAwait(false);
        return await ResultVerdict.Judge(job, new CompressionOutput(encoded.Data, encoded.Kind, quality: encoded.Quality, ssim: encoded.Ssim,
            missedTarget: encoded.MissedTarget, level: encoded.Level, alternative: encoded.Alternative), OriginalPassThrough.Instance).ConfigureAwait(false);
    }

    async Task<Encoded?> Guarded(RgbaImage baseImage, RgbaImage reference, EncodeSettings settings, double threshold, OutputPlan plan,
        bool wasResized, Action<double> progress, CancellationToken cancellation)
    {
        var candidate = await GuardedEncode(baseImage, reference, settings, threshold, wasResized, progress, cancellation).ConfigureAwait(false);
        if (candidate == null) return null;
        var data = await Task.Run(() => Codec.Finish(candidate.Data, plan.Kind), cancellation).ConfigureAwait(false);
        return new Encoded(data, plan.Kind, candidate.Quality, candidate.Ssim, Level(candidate, plan.Kind, wasResized));
    }

    int DecodeCap(SourceImage source, Goal goal)
    {
        var cap = goal.MaxLongEdge() ?? source.LongEdge;
        if (source.PixelCount > maxDecodePixels)
        {
            var factor = Math.Sqrt((double)maxDecodePixels / source.PixelCount);
            cap = Math.Min(cap, Math.Max(1, (int)(source.LongEdge * factor)));
        }
        return cap;
    }

    static ImageTraits Traits(RgbaImage image, SourceImage source, ImageKind kind)
    {
        var screenshot = ScreenshotClassifier.ScreenshotTraits(source.Dpi, source.UserComment, source.Width, source.Height, kind,
            ScreenshotClassifier.IsInScreenshotFolder(source.Path));
        return new ImageTraits(ImageAnalysis.Analyze(image).HasAlpha, ScreenshotClassifier.Classify(image).Content, screenshot.IsScreenshot,
            screenshot.IsRetina);
    }

    RgbaImage HalvedForRetina(RgbaImage image, int sourceLongEdge)
    {
        var target = sourceLongEdge / 2;
        var current = image.LongEdge;
        if (current <= target) return image;
        return Codec.Render(image, (double)target / current, false);
    }

    static EncodeSettings Settings(OutputPlan plan, SourceImage source, byte[]? icc, double resizeFactor)
    {
        var dpi = source.Dpi * resizeFactor;
        var exif = ExifCodec.ForReencode(source.Exif, dpi);
        return new EncodeSettings(plan.Kind, plan.Palettize, new EncodeMetadata(exif, source.Iptc, icc, dpi));
    }

    async Task<Encoded?> AtMost(long budget, Job job, RgbaImage baseImage, RgbaImage reference, EncodeSettings settings,
        OutputPlan plan, bool wasResized, Action<double> progress, CancellationToken cancellation)
    {
        var best = await Guarded(baseImage, reference, settings, QualityGuard.DefaultThreshold, plan, wasResized,
            f => progress(0.15 + 0.35 * f), cancellation).ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        if (best != null && best.Data.Length <= budget) return best;

        var found = await TargetSizeSearch.Run(baseImage, settings, budget, best?.Quality, f => progress(0.50 + 0.45 * f), cancellation, Codec)
            .ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        if (found == null) return null;
        var data = await Task.Run(() => Codec.Finish(found.Data, plan.Kind), cancellation).ConfigureAwait(false);
        var ssim = await Task.Run(() => Score(reference, data), cancellation).ConfigureAwait(false);
        var level = Level(found with { Data = data, Ssim = ssim }, plan.Kind, wasResized || found.Scale < 1);
        var alternative = best != null ? new QualityAlternative(best.Data, plan.Kind, best.Level ?? QualityLevel.NoVisibleDifference) : null;
        return new Encoded(data, plan.Kind, found.Quality, ssim, level, data.Length > budget, alternative);
    }

    double? Score(RgbaImage reference, byte[] data) =>
        Codec.Measure(QualityGuard.Reference(reference.Pixels, reference.Width, reference.Height, reference.Stride), data);

    internal static QualityLevel? Level(Candidate candidate, ImageKind kind, bool resized)
    {
        if (candidate.Ssim is not { } ssim) return resized ? QualityLevel.SlightlyVisible : null;
        if (!kind.IsLossy() && ssim >= 1 && !resized) return QualityLevel.Lossless;
        var measured = QualityLevels.FromSsim(ssim);
        if (resized && measured == QualityLevel.NoVisibleDifference) return QualityLevel.SlightlyVisible;
        return measured;
    }

    internal static Task<CompressionOutput> PassThrough(Job job) => OriginalPassThrough.Instance.Keep(job, PassThroughReason.AlreadyOptimal);

    async Task<Candidate?> GuardedEncode(RgbaImage baseImage, RgbaImage reference, EncodeSettings settings, double threshold,
        bool allowFallback, Action<double> progress, CancellationToken cancellation)
    {
        var plane = await Task.Run(() => QualityGuard.Reference(reference.Pixels, reference.Width, reference.Height, reference.Stride), cancellation)
            .ConfigureAwait(false);
        var kind = settings.Kind;
        if (!kind.IsLossy())
        {
            progress(0.3);
            var lossless = await Task.Run(() => Codec.Lossless(baseImage, settings, plane, threshold), cancellation).ConfigureAwait(false);
            progress(1);
            return lossless;
        }

        var total = (double)(GuardIterations + 1);
        var step = 0.0;
        var found = await QualityGuard.LowestPassingQuality(GuardQualityRange.Lower, GuardQualityRange.Upper, GuardIterations, threshold,
            quality => Task.Run(() =>
            {
                var data = Codec.Encode(baseImage, kind, quality, settings.Metadata);
                var score = Codec.Measure(plane, data) ?? 0;
                step += 1;
                progress(step / total);
                return (data, score);
            }, cancellation), cancellation).ConfigureAwait(false);
        if (found is { } hit) return new Candidate(hit.Payload, hit.Quality, hit.Score, 1);
        if (!allowFallback) return null;
        var fallbackQuality = GuardQualityRange.Upper;
        var fallback = await Task.Run(() => Codec.Encode(baseImage, kind, fallbackQuality, settings.Metadata), cancellation).ConfigureAwait(false);
        return new Candidate(fallback, fallbackQuality, null, 1);
    }
}
