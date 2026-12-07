using Smallarizo.Core;

namespace Smallarizo.Imaging;

internal static class TargetSizeSearch
{
    static readonly (double Lower, double Upper) QualityRange = (0.40, 0.92);
    const double ProbeQuality = 0.75;
    const int MaxScaleRetries = 4;
    const double AcceptLowerBound = 0.90;
    const double PaletteThreshold = 0.95;

    public static async Task<Candidate?> Run(RgbaImage image, EncodeSettings settings, long budget, double? qualityCap,
        Action<double> progress, CancellationToken cancellation, IRasterCodec? codec = null)
    {
        codec ??= NativeRasterCodec.Instance;
        var kind = settings.Kind;
        if (!kind.IsLossy()) return await Task.Run(() => PngSearch(codec, image, settings, budget, progress, cancellation), cancellation).ConfigureAwait(false);
        var probe = await Task.Run(() => codec.Encode(image, kind, Math.Min(ProbeQuality, qualityCap ?? ProbeQuality), settings.Metadata),
            cancellation).ConfigureAwait(false);
        var scale = Math.Min(1, Math.Sqrt((double)budget / probe.Length) * 1.05);
        Candidate? smallest = null;
        var totalSteps = (double)(MaxScaleRetries + 1);

        for (var attempt = 0; attempt <= MaxScaleRetries; attempt++)
        {
            cancellation.ThrowIfCancellationRequested();
            progress(attempt / totalSteps);
            var currentScale = scale;
            var working = await Task.Run(() => codec.Render(image, currentScale, false), cancellation).ConfigureAwait(false);
            var low = QualityRange.Lower;
            var high = Math.Max(low, Math.Min(QualityRange.Upper, qualityCap ?? QualityRange.Upper));
            var round1 = Enumerable.Range(0, 4).Select(i => low + (high - low) * i / 3).ToArray();
            var results = await EncodeParallel(codec, working, settings, round1, scale, cancellation).ConfigureAwait(false);
            var lowest = results.MinBy(c => c.Data.Length);
            if (lowest != null && (smallest == null || lowest.Data.Length < smallest.Data.Length)) smallest = lowest;
            var best = BestFitting(results, budget);
            if (best == null)
            {
                scale *= 0.85;
                continue;
            }
            if (best.Data.Length >= AcceptLowerBound * budget || best.Quality == high) return best;

            cancellation.ThrowIfCancellationRequested();
            progress((attempt + 0.5) / totalSteps);
            var lowerQ = best.Quality ?? low;
            var upperQ = round1.Where(q => q > lowerQ).DefaultIfEmpty(high).First();
            var round2 = Enumerable.Range(1, 4).Select(i => lowerQ + (upperQ - lowerQ) * i / 5).ToArray();
            results = await EncodeParallel(codec, working, settings, round2, scale, cancellation).ConfigureAwait(false);
            var refined = BestFitting(results, budget);
            if (refined != null && refined.Data.Length > best.Data.Length) best = refined;
            return best;
        }
        return smallest;
    }

    static Candidate? PngSearch(IRasterCodec codec, RgbaImage image, EncodeSettings settings, long budget, Action<double> progress, CancellationToken cancellation)
    {
        var scale = 1.0;
        Candidate? smallest = null;
        var attempts = MaxScaleRetries + 2;
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            cancellation.ThrowIfCancellationRequested();
            progress((double)attempt / attempts);
            var scaled = codec.Render(image, scale, false);
            var metadata = settings.Metadata with { Dpi = settings.Metadata.Dpi * scale };
            var scaledSettings = new EncodeSettings(ImageKind.Png, settings.Palettize, metadata);
            var encoded = codec.Lossless(scaled, settings.Kind == ImageKind.Png ? scaledSettings : settings, null, PaletteThreshold);
            var candidate = new Candidate(encoded.Data, null, encoded.Ssim, scale);
            if (candidate.Data.Length <= budget) return candidate;
            if (smallest == null || candidate.Data.Length < smallest.Data.Length) smallest = candidate;
            scale *= Math.Min(0.85, Math.Sqrt((double)budget / candidate.Data.Length) * 0.97);
        }
        return smallest;
    }

    static Candidate? BestFitting(IEnumerable<Candidate> candidates, long budget) =>
        candidates.Where(c => c.Data.Length <= budget).MaxBy(c => c.Data.Length);

    static async Task<List<Candidate>> EncodeParallel(IRasterCodec codec, RgbaImage image, EncodeSettings settings, double[] qualities, double scale,
        CancellationToken cancellation)
    {
        var tasks = qualities.Select(q => Task.Run(() =>
        {
            cancellation.ThrowIfCancellationRequested();
            return new Candidate(codec.Encode(image, settings.Kind, q, settings.Metadata with { Dpi = settings.Metadata.Dpi * scale }), q, null, scale);
        }, cancellation));
        var all = await Task.WhenAll(tasks).ConfigureAwait(false);
        return all.OrderBy(c => c.Quality ?? 0).ToList();
    }
}
