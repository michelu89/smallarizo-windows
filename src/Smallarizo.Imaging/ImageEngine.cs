using Smallarizo.Core;
using Smallarizo.Imaging.Metadata;

namespace Smallarizo.Imaging;

public sealed class ImageEngine(long maxDecodePixels = JobScheduler.MaxDecodedPixels) : ICompressionEngine
{
    static readonly (double Lower, double Upper) GuardQualityRange = (0.30, 0.95);
    const int GuardIterations = 6;

    readonly long maxDecodePixels = Math.Max(maxDecodePixels, 1);

    public static bool CanWrite(ImageKind kind) => ImageCodec.CanEncode(kind);

    public bool Supports(ImageKind kind) => kind.IsRaster();

    public async Task<CompressionOutput> CompressAsync(Job job, Action<double> progress, Action<int, int> pages, CancellationToken cancellation)
    {
        if (job.OutputPreference != OutputPreference.Webp) return await CompressPlanned(job, progress, cancellation).ConfigureAwait(false);
        var webp = await CompressPlanned(job, f => progress(f * 0.5), cancellation).ConfigureAwait(false);
        var regular = await CompressPlanned(job.WithPreference(OutputPreference.Automatic), f => progress(0.5 + f * 0.5), cancellation)
            .ConfigureAwait(false);
        if (webp.Kind != ImageKind.Webp || regular.Kind == ImageKind.Webp || regular.PassThrough != null || regular.Data.Length >= webp.Data.Length)
        {
            return webp;
        }
        var notes = new HashSet<ResultNote>(regular.Notes) { ResultNote.WebpWouldBeLarger };
        return new CompressionOutput(regular.Data, regular.Kind, regular.PassThrough, regular.Quality, regular.Ssim, regular.MissedTarget, notes,
            regular.Level, regular.Alternative);
    }

    async Task<CompressionOutput> CompressPlanned(Job job, Action<double> progress, CancellationToken cancellation)
    {
        progress(0.02);
        var source = await Task.Run(() => ImageCodec.Open(job.SourcePath, job.Kind), cancellation).ConfigureAwait(false);

        if (source.Frames > 1)
        {
            var original = await ReadOriginal(job).ConfigureAwait(false);
            progress(1);
            return new CompressionOutput(original, job.Kind, job.Kind == ImageKind.Tiff ? PassThroughReason.MultiPage : PassThroughReason.Animated);
        }

        var cap = DecodeCap(source, job.Goal);
        var (decoded, icc) = await Task.Run(() => ImageCodec.Decode(source, cap, false), cancellation).ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        progress(0.08);

        var traits = Traits(decoded, source, job.Kind);
        var plan = EngineRouter.Plan(job.Kind, job.Goal, traits, job.OutputPreference, ImageCodec.CanEncode);
        if (!ImageCodec.CanEncode(plan.Kind)) return await PassThrough(job).ConfigureAwait(false);
        if (plan.Kind == job.Kind && job.Kind is ImageKind.Bmp or ImageKind.Gif) return await PassThrough(job).ConfigureAwait(false);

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

        if (job.ByteBudget is { } budget && budget < job.OriginalBytes)
        {
            return await AtMost(budget, job, baseImage, working, settings, plan, wasResized, progress, cancellation).ConfigureAwait(false);
        }
        var candidate = await GuardedEncode(baseImage, working, settings, job.Goal.MinimumSsim(), wasResized,
            f => progress(0.15 + 0.80 * f), cancellation).ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();

        var finalData = candidate?.Data;
        if (plan.Kind == ImageKind.Png && finalData != null) finalData = await Task.Run(() => ImageCodec.Oxipng(finalData), cancellation).ConfigureAwait(false);
        progress(1);
        if (candidate != null && finalData != null && finalData.Length < job.OriginalBytes)
        {
            return new CompressionOutput(finalData, plan.Kind, quality: candidate.Quality, ssim: candidate.Ssim,
                level: Level(candidate, plan.Kind, wasResized));
        }
        return await PassThrough(job).ConfigureAwait(false);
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

    static RgbaImage HalvedForRetina(RgbaImage image, int sourceLongEdge)
    {
        var target = sourceLongEdge / 2;
        var current = image.LongEdge;
        if (current <= target) return image;
        return ImageCodec.Render(image, (double)target / current, false);
    }

    static EncodeSettings Settings(OutputPlan plan, SourceImage source, byte[]? icc, double resizeFactor)
    {
        var dpi = source.Dpi * resizeFactor;
        var exif = ExifCodec.ForReencode(source.Exif, dpi);
        return new EncodeSettings(plan.Kind, plan.Palettize, new EncodeMetadata(exif, source.Iptc, icc, dpi));
    }

    async Task<CompressionOutput> AtMost(long budget, Job job, RgbaImage baseImage, RgbaImage reference, EncodeSettings settings,
        OutputPlan plan, bool wasResized, Action<double> progress, CancellationToken cancellation)
    {
        var best = await GuardedEncode(baseImage, reference, settings, QualityGuard.DefaultThreshold, wasResized,
            f => progress(0.15 + 0.35 * f), cancellation).ConfigureAwait(false);
        var bestData = best?.Data;
        if (plan.Kind == ImageKind.Png && bestData != null) bestData = await Task.Run(() => ImageCodec.Oxipng(bestData), cancellation).ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        if (best != null && bestData != null && bestData.Length <= budget)
        {
            progress(1);
            if (bestData.Length >= job.OriginalBytes) return await PassThrough(job).ConfigureAwait(false);
            return new CompressionOutput(bestData, plan.Kind, quality: best.Quality, ssim: best.Ssim, level: Level(best, plan.Kind, wasResized));
        }

        var found = await TargetSizeSearch.Run(baseImage, settings, budget, best?.Quality, f => progress(0.50 + 0.45 * f), cancellation)
            .ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        if (found == null) return await PassThrough(job).ConfigureAwait(false);
        var data = found.Data;
        if (plan.Kind == ImageKind.Png) data = await Task.Run(() => ImageCodec.Oxipng(data), cancellation).ConfigureAwait(false);
        var ssim = await Task.Run(() => Score(reference, data), cancellation).ConfigureAwait(false);
        progress(1);
        if (data.Length >= job.OriginalBytes) return await PassThrough(job).ConfigureAwait(false);
        var measured = new Candidate(data, found.Quality, ssim, found.Scale);
        var level = Level(measured, plan.Kind, wasResized || found.Scale < 1);
        QualityAlternative? alternative = null;
        if (best != null && bestData != null && bestData.Length < job.OriginalBytes && bestData.Length > data.Length)
        {
            alternative = new QualityAlternative(bestData, plan.Kind, Level(best, plan.Kind, wasResized) ?? QualityLevel.NoVisibleDifference);
        }
        return new CompressionOutput(data, plan.Kind, quality: found.Quality, ssim: ssim, missedTarget: data.Length > budget, level: level,
            alternative: alternative);
    }

    static double? Score(RgbaImage reference, byte[] data)
    {
        var plane = QualityGuard.Reference(reference.Pixels, reference.Width, reference.Height, reference.Stride);
        var decoded = ImageCodec.DecodeBytes(data);
        if (decoded == null) return null;
        return QualityGuard.Ssim(plane, decoded.Pixels, decoded.Width, decoded.Height, decoded.Stride);
    }

    internal static QualityLevel? Level(Candidate candidate, ImageKind kind, bool resized)
    {
        if (candidate.Ssim is not { } ssim) return resized ? QualityLevel.SlightlyVisible : null;
        if (!kind.IsLossy() && ssim >= 1 && !resized) return QualityLevel.Lossless;
        var measured = QualityLevels.FromSsim(ssim);
        if (resized && measured == QualityLevel.NoVisibleDifference) return QualityLevel.SlightlyVisible;
        return measured;
    }

    static async Task<byte[]> ReadOriginal(Job job)
    {
        try
        {
            return await File.ReadAllBytesAsync(job.SourcePath).ConfigureAwait(false);
        }
        catch (IOException)
        {
            throw new CompressionException(CompressionError.Unreadable);
        }
        catch (UnauthorizedAccessException)
        {
            throw new CompressionException(CompressionError.Unreadable);
        }
    }

    internal static async Task<CompressionOutput> PassThrough(Job job)
    {
        var original = await ReadOriginal(job).ConfigureAwait(false);
        var stripped = MetadataSanitizer.LosslessStrip(original, job.Kind);
        if (stripped != null && stripped.Length <= job.OriginalBytes) return new CompressionOutput(stripped, job.Kind, PassThroughReason.AlreadyOptimal);
        return new CompressionOutput(original, job.Kind, PassThroughReason.AlreadyOptimal);
    }

    internal static async Task<Candidate?> GuardedEncode(RgbaImage baseImage, RgbaImage reference, EncodeSettings settings, double threshold,
        bool allowFallback, Action<double> progress, CancellationToken cancellation)
    {
        var plane = await Task.Run(() => QualityGuard.Reference(reference.Pixels, reference.Width, reference.Height, reference.Stride), cancellation)
            .ConfigureAwait(false);
        var kind = settings.Kind;
        if (!kind.IsLossy())
        {
            progress(0.3);
            var lossless = kind == ImageKind.Png
                ? await Task.Run(() => PngEncoder.Best(baseImage, settings, plane, threshold), cancellation).ConfigureAwait(false)
                : new Candidate(await Task.Run(() => ImageCodec.Encode(baseImage, kind, null, settings.Metadata), cancellation).ConfigureAwait(false),
                    null, 1, 1);
            progress(1);
            return lossless;
        }

        var total = (double)(GuardIterations + 1);
        var step = 0.0;
        var found = await QualityGuard.LowestPassingQuality(GuardQualityRange.Lower, GuardQualityRange.Upper, GuardIterations, threshold,
            quality => Task.Run(() =>
            {
                var data = ImageCodec.Encode(baseImage, kind, quality, settings.Metadata);
                var decoded = ImageCodec.DecodeBytes(data);
                var score = decoded == null ? 0 : QualityGuard.Ssim(plane, decoded.Pixels, decoded.Width, decoded.Height, decoded.Stride);
                step += 1;
                progress(step / total);
                return (data, score);
            }, cancellation), cancellation).ConfigureAwait(false);
        if (found is { } hit) return new Candidate(hit.Payload, hit.Quality, hit.Score, 1);
        if (!allowFallback) return null;
        var fallbackQuality = GuardQualityRange.Upper;
        var fallback = await Task.Run(() => ImageCodec.Encode(baseImage, kind, fallbackQuality, settings.Metadata), cancellation).ConfigureAwait(false);
        return new Candidate(fallback, fallbackQuality, null, 1);
    }
}
