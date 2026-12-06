using Smallarizo.Core;
using Smallarizo.Storage;

namespace Smallarizo.App;

public static class SelfTest
{
    public static async Task<bool> Run(string folder)
    {
        Directory.CreateDirectory(folder);
        var report = new System.Text.StringBuilder();
        var ok = true;
        void Check(bool condition, string what)
        {
            report.AppendLine((condition ? "PASS " : "FAIL ") + what);
            ok &= condition;
        }
        var photo = Path.Combine(folder, "photo.jpg");
        var rng = new Random(7);
        var pixels = new byte[2400 * 1600 * 4];
        for (var y = 0; y < 1600; y++)
        {
            for (var x = 0; x < 2400; x++)
            {
                var i = (y * 2400 + x) * 4;
                pixels[i] = (byte)Math.Clamp(x / 10 + rng.Next(-20, 21), 0, 255);
                pixels[i + 1] = (byte)Math.Clamp((int)(128 + 100 * Math.Sin(x / 90.0) * Math.Cos(y / 70.0)) + rng.Next(-20, 21), 0, 255);
                pixels[i + 2] = (byte)Math.Clamp(255 - y / 7 + rng.Next(-20, 21), 0, 255);
                pixels[i + 3] = 255;
            }
        }
        File.WriteAllBytes(photo, Smallarizo.Imaging.ImageCodec.Encode(new Smallarizo.Imaging.RgbaImage(2400, 1600, pixels), ImageKind.Jpeg, 1.0, Smallarizo.Imaging.EncodeMetadata.None));
        File.WriteAllText(photo + ":Zone.Identifier", "[ZoneTransfer]" + Environment.NewLine + "ZoneId=3" + Environment.NewLine);
        var before = File.ReadAllBytes(photo);
        var stamp = File.GetLastWriteTimeUtc(photo);

        foreach (var (goal, mb, mode) in new[] { (Goal.Auto, (double?)null, SaveMode.NextToOriginal), (Goal.CustomSize, (double?)0.3, SaveMode.TemporaryOnly), (Goal.Smallest, (double?)null, SaveMode.TemporaryOnly) })
        {
            var state = new AppState(new AppSettings(Path.Combine(folder, "settings.json")));
            state.Settings.SaveMode = mode;
            state.ReceiveExternal(new[] { photo }, goal, mb is double m ? TargetSizeChoice.Custom.Bytes(m) : null);
            var started = DateTime.UtcNow;
            while ((state.Items.Count == 0 || state.IsProcessing) && DateTime.UtcNow - started < TimeSpan.FromSeconds(90)) await Task.Delay(100);
            await Task.Delay(800);
            var item = state.Items.FirstOrDefault();
            var result = item?.Result;
            Check(result != null, $"{goal}: finished ({item?.State.Status}, {item?.State.Error})");
            if (result == null) continue;
            Check(File.Exists(result.OutputPath), $"{goal}: result file exists");
            Check(result.OutputBytes < result.OriginalBytes, $"{goal}: smaller {result.OriginalBytes} -> {result.OutputBytes} ({result.Level})");
            if (mb is double limit) Check(result.OutputBytes <= TargetSizeChoice.Custom.Bytes(limit), $"{goal}: under {limit} MB");
            if (mode == SaveMode.NextToOriginal)
            {
                var saved = item!.SavedPath;
                Check(saved != null && File.Exists(saved) && OriginalWriter.KnownSuffixes.Any(s => Path.GetFileName(saved).Contains(s, StringComparison.Ordinal)), $"{goal}: saved next to original as {Path.GetFileName(saved)}");
                Check(saved != null && File.Exists(saved + ":Zone.Identifier"), $"{goal}: Zone.Identifier copied");
            }
        }
        var pdf = Path.Combine(folder, "pages.pdf");
        var merged = Smallarizo.Pdf.PdfMerger.Merge(new[] { new Smallarizo.Pdf.MergeSource(photo, ImageKind.Jpeg), new Smallarizo.Pdf.MergeSource(photo, ImageKind.Jpeg) }, pdf);
        Check(merged.PageCount == 2 && File.Exists(pdf), $"PDF merge: {merged.PageCount} pages");
        var pdfState = new AppState(new AppSettings(Path.Combine(folder, "settings.json")));
        pdfState.ReceiveExternal(new[] { pdf }, Goal.Auto);
        var pdfStarted = DateTime.UtcNow;
        while ((pdfState.Items.Count == 0 || pdfState.IsProcessing) && DateTime.UtcNow - pdfStarted < TimeSpan.FromSeconds(90)) await Task.Delay(100);
        var pdfResult = pdfState.Items.FirstOrDefault()?.Result;
        Check(pdfResult != null && File.Exists(pdfResult.OutputPath), $"PDF shrink: {pdfResult?.OriginalBytes} -> {pdfResult?.OutputBytes} {pdfResult?.PassThrough}");
        Check(before.AsSpan().SequenceEqual(File.ReadAllBytes(photo)) && File.GetLastWriteTimeUtc(photo) == stamp, "original untouched");
        Check(L.T("Show in Explorer") != "Show in Explorer" || !L.IsGerman, "translations load");
        report.AppendLine(ok ? "ALL PASSED" : "FAILURES");
        File.WriteAllText(Path.Combine(folder, "selftest.txt"), report.ToString());
        return ok;
    }
}
