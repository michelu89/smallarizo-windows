using Smallarizo.Core;

namespace Smallarizo.Pdf;

public delegate Task<byte[]> PdfOptimizer(double dpi, double quality, Action<double> progress);

public sealed record PdfSearchResult(byte[] Data, bool Missed, double Dpi, double Quality, byte[]? Best);

public static class PdfTargetSearch
{
    public static IReadOnlyList<(double Dpi, double Quality)> Steps((double Dpi, double Quality) goal) =>
        [.. new double[] { goal.Dpi, 120, 96, 72, 60, 50 }.Where(d => d <= goal.Dpi).Distinct()
            .SelectMany(dpi => new[] { goal.Quality, 0.5, 0.4 }.Where(q => q <= goal.Quality).Distinct().Select(q => (dpi, q)))
            .OrderByDescending(step => step.dpi * step.dpi * step.q)];

    public static int MaxTries(int steps) => steps <= 2 ? steps : 2 + (int)Math.Ceiling(Math.Log2(steps - 1));

    public static async Task<PdfSearchResult> Run(long budget, (double Dpi, double Quality) goal, PdfOptimizer optimize, Action<double> progress,
        CancellationToken cancellation)
    {
        var steps = Steps(goal);
        var tries = MaxTries(steps.Count);
        var tried = 0;
        (byte[] Data, double Dpi, double Quality)? smallest = null;
        byte[]? best = null;
        (byte[] Data, double Dpi, double Quality)? found = null;

        async Task<bool> Fits(int index)
        {
            cancellation.ThrowIfCancellationRequested();
            var (dpi, quality) = steps[index];
            var start = (double)tried / tries;
            var data = await optimize(dpi, quality, f => progress(start + Math.Clamp(f, 0, 1) / tries)).ConfigureAwait(false);
            tried++;
            best ??= data;
            if (smallest == null || data.Length < smallest.Value.Data.Length) smallest = (data, dpi, quality);
            if (data.Length > budget) return false;
            found = (data, dpi, quality);
            return true;
        }

        if (await Fits(0).ConfigureAwait(false)) return Result(false);
        var low = 0;
        var high = steps.Count - 1;
        if (high == 0 || !await Fits(high).ConfigureAwait(false)) return Result(true);
        var fitting = found;
        while (high - low > 1)
        {
            var middle = (low + high) / 2;
            if (await Fits(middle).ConfigureAwait(false))
            {
                high = middle;
                fitting = found;
            }
            else low = middle;
        }
        found = fitting;
        return Result(false);

        PdfSearchResult Result(bool missed)
        {
            progress(1);
            var pick = missed ? smallest : found;
            if (pick is not { } chosen) throw new CompressionException(CompressionError.EncodingFailed);
            return new PdfSearchResult(chosen.Data, missed, chosen.Dpi, chosen.Quality, best);
        }
    }
}
