using Smallarizo.Core;

namespace Smallarizo.Pdf;

public sealed class PdfEngine : ICompressionEngine
{
    public static bool IsAvailable => Imaging.Native.SmzNative.IsAvailable;

    public bool Supports(ImageKind kind) => kind == ImageKind.Pdf;

    public static (double Dpi, double Quality) Settings(Goal goal) => goal switch
    {
        Goal.Auto => (150, 0.75),
        Goal.Email5MB => (150, 0.7),
        Goal.Portal2MB => (120, 0.65),
        Goal.Messenger => (120, 0.7),
        Goal.Smallest => (96, 0.55),
        _ => (150, 0.7),
    };

    public static QualityLevel Level(double dpi, double quality)
    {
        var reference = Settings(Goal.Auto);
        if (dpi >= reference.Dpi && quality >= reference.Quality) return QualityLevel.NoVisibleDifference;
        if (dpi >= 110 && quality >= 0.6) return QualityLevel.SlightlyVisible;
        return QualityLevel.ClearlyVisible;
    }

    public async Task<CompressionOutput> CompressAsync(Job job, Action<double> progress, Action<int, int> pages, CancellationToken cancellation)
    {
        progress(0.02);
        var preflight = await Task.Run(() => PdfPreflight.Inspect(job.SourcePath, job.Password), cancellation).ConfigureAwait(false);
        var notes = new HashSet<ResultNote>();
        if (preflight.IsPdfA) notes.Add(ResultNote.PdfA);
        if (preflight.IsEncrypted) notes.Add(ResultNote.StillEncrypted);
        if (preflight.IsSigned) return await PassThrough(job, PassThroughReason.SignedPdf, notes).ConfigureAwait(false);
        if (!IsAvailable) return await PassThrough(job, PassThroughReason.AlreadyOptimal, notes).ConfigureAwait(false);

        var usesBudget = job.ByteBudget != null || job.Goal.TargetBytes() != null || job.Goal == Goal.CustomSize;
        var basis = usesBudget ? Settings(Goal.Auto) : Settings(job.Goal);
        if (job.ByteBudget is { } budget && budget < job.OriginalBytes)
        {
            var search = await TargetSearch(job, budget, basis, progress, pages, cancellation).ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            progress(1);
            if (search.Data.Length >= job.OriginalBytes) return await PassThrough(job, PassThroughReason.AlreadyOptimal, notes).ConfigureAwait(false);
            QualityAlternative? alternative = null;
            if (search.Best is { } best && best.Length > search.Data.Length && best.Length < job.OriginalBytes)
            {
                alternative = new QualityAlternative(best, ImageKind.Pdf, Level(basis.Dpi, basis.Quality));
            }
            return new CompressionOutput(search.Data, ImageKind.Pdf, missedTarget: search.Missed, notes: notes,
                level: Level(search.Dpi, search.Quality), alternative: alternative);
        }
        var data = await Optimize(job.SourcePath, job.Password, basis.Dpi, basis.Quality, progress, pages, cancellation).ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        progress(1);
        if (data.Length >= job.OriginalBytes) return await PassThrough(job, PassThroughReason.AlreadyOptimal, notes).ConfigureAwait(false);
        return new CompressionOutput(data, ImageKind.Pdf, notes: notes, level: Level(basis.Dpi, basis.Quality));
    }

    static async Task<CompressionOutput> PassThrough(Job job, PassThroughReason reason, HashSet<ResultNote> notes)
    {
        byte[] original;
        try
        {
            original = await File.ReadAllBytesAsync(job.SourcePath).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new CompressionException(CompressionError.Unreadable);
        }
        return new CompressionOutput(original, ImageKind.Pdf, reason, notes: notes);
    }

    sealed record SearchResult(byte[] Data, bool Missed, double Dpi, double Quality, byte[]? Best);

    static async Task<SearchResult> TargetSearch(Job job, long budget, (double Dpi, double Quality) goal, Action<double> progress,
        Action<int, int> pages, CancellationToken cancellation)
    {
        var dpis = new double[] { goal.Dpi, 120, 96, 72, 60, 50 }.Where(d => d <= goal.Dpi).ToArray();
        (byte[] Data, double Dpi, double Quality)? smallest = null;
        byte[]? best = null;
        for (var step = 0; step < dpis.Length; step++)
        {
            cancellation.ThrowIfCancellationRequested();
            var dpi = dpis[step];
            var basis = (double)step / dpis.Length;
            foreach (var quality in new[] { goal.Quality, 0.5, 0.4 }.Where(q => q <= goal.Quality))
            {
                var data = await Optimize(job.SourcePath, job.Password, dpi, quality, f => progress(basis + f / dpis.Length), pages, cancellation)
                    .ConfigureAwait(false);
                best ??= data;
                if (data.Length <= budget) return new SearchResult(data, false, dpi, quality, best);
                if (smallest == null || data.Length < smallest.Value.Data.Length) smallest = (data, dpi, quality);
            }
        }
        if (smallest is not { } found) throw new CompressionException(CompressionError.EncodingFailed);
        return new SearchResult(found.Data, true, found.Dpi, found.Quality, best);
    }

    internal static Task<byte[]> Optimize(string path, string? password, double dpi, double quality, Action<double> progress,
        Action<int, int> pages, CancellationToken cancellation) =>
        Task.Run(() =>
        {
            using var session = QpdfSession.Open(path, password);
            return session.Optimize(dpi, quality, progress, pages, cancellation);
        }, cancellation);
}
