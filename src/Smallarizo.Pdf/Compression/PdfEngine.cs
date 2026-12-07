using Smallarizo.Core;

namespace Smallarizo.Pdf;

public sealed class PdfEngine : ICompressionEngine
{
    public static bool IsAvailable => Imaging.Native.SmzNative.IsAvailable;

    public bool Supports(ImageKind kind) => kind == ImageKind.Pdf;

    public static (double Dpi, double Quality) Settings(Goal goal)
    {
        var spec = GoalSpec.For(goal);
        return (spec.PdfDpi, spec.PdfQuality);
    }

    public static QualityLevel Level(double dpi, double quality)
    {
        var reference = Settings(Goal.Auto);
        var smallest = Settings(Goal.Smallest);
        if (dpi >= reference.Dpi && quality >= reference.Quality) return QualityLevel.NoVisibleDifference;
        if (dpi > smallest.Dpi && quality > smallest.Quality) return QualityLevel.SlightlyVisible;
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

        var basis = Settings(job.Goal);
        if (job.ByteBudget is { } budget && budget < job.OriginalBytes)
        {
            var search = await PdfTargetSearch.Run(budget, basis,
                (dpi, quality, report) => Optimize(job.SourcePath, job.Password, dpi, quality, report, pages, cancellation), progress, cancellation)
                .ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            progress(1);
            var alternative = search.Best is { } best ? new QualityAlternative(best, ImageKind.Pdf, Level(basis.Dpi, basis.Quality)) : null;
            return await Judge(job, new CompressionOutput(search.Data, ImageKind.Pdf, missedTarget: search.Missed, notes: notes,
                level: Level(search.Dpi, search.Quality), alternative: alternative)).ConfigureAwait(false);
        }
        var data = await Optimize(job.SourcePath, job.Password, basis.Dpi, basis.Quality, progress, pages, cancellation).ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        progress(1);
        return await Judge(job, new CompressionOutput(data, ImageKind.Pdf, notes: notes, level: Level(basis.Dpi, basis.Quality))).ConfigureAwait(false);
    }

    static Task<CompressionOutput> Judge(Job job, CompressionOutput output) =>
        ResultVerdict.Judge(job with { Kind = ImageKind.Pdf }, output, Imaging.OriginalPassThrough.Instance);

    static Task<CompressionOutput> PassThrough(Job job, PassThroughReason reason, HashSet<ResultNote> notes) =>
        Imaging.OriginalPassThrough.Instance.Keep(job with { Kind = ImageKind.Pdf }, reason, notes);

    internal static Task<byte[]> Optimize(string path, string? password, double dpi, double quality, Action<double> progress,
        Action<int, int> pages, CancellationToken cancellation) =>
        Task.Run(() =>
        {
            using var session = QpdfSession.Open(path, password);
            return session.Optimize(dpi, quality, progress, pages, cancellation);
        }, cancellation);
}
