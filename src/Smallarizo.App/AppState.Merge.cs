using Smallarizo.Core;
using Smallarizo.Pdf;

namespace Smallarizo.App;

public sealed partial class AppState
{
    public List<FileItem> MergeCandidates => Items.Where(i => i.Result != null).ToList();

    public bool CanMerge => !IsProcessing && MergeCandidates.Count >= 2;

    public List<FileItem> MergeItems => MergeOrder.Select(id => Items.FirstOrDefault(i => i.Id == id && i.Result != null)).OfType<FileItem>().ToList();

    public void RequestMerge()
    {
        if (!CanMerge) return;
        MergeOrder = MergeCandidates.Select(i => i.Id).ToList();
        Send(PanelEventKind.MergeRequested);
    }

    public void MoveMergeItem(Guid id, int delta)
    {
        var index = MergeOrder.IndexOf(id);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= MergeOrder.Count) return;
        (MergeOrder[index], MergeOrder[target]) = (MergeOrder[target], MergeOrder[index]);
        Notify();
    }

    public void MoveMergeItemTo(Guid id, int target)
    {
        var index = MergeOrder.IndexOf(id);
        if (index < 0) return;
        MergeOrder.RemoveAt(index);
        MergeOrder.Insert(Math.Clamp(target, 0, MergeOrder.Count), id);
        Notify();
    }

    public void CancelMerge() => Send(PanelEventKind.MergeCancelled);

    public MergeWarnings MergeWarnings => new(MergeItems.Select(i => i.Result).OfType<JobResult>());

    public async void CreateMergedPdf()
    {
        var sources = MergeItems.Select(i => i.Result).OfType<JobResult>()
            .Select(r => new MergeSource(r.SourcePath, r.SourceKind, SessionPasswords.GetValueOrDefault(r.SourcePath))).ToList();
        if (sources.Count < 2 || IsMerging) return;
        var folder = NewInboxFolder();
        Directory.CreateDirectory(folder);
        var output = Path.Combine(folder, L.T("Combined") + ".pdf");
        var goal = MergeFitsSize ? Goal.CustomSize : Goal.Auto;
        long? target = MergeFitsSize ? Settings.TargetBytes : null;
        IsMerging = true;
        Notify();
        Log.Write($"merge: {sources.Count} sources");
        try
        {
            var merged = await Task.Run(() => PdfMerger.Merge(sources, output));
            IsMerging = false;
            MergeInfos[merged.Path] = new MergeInfo(merged.PageCount, sources.Count, merged.Notes, target);
            Send(PanelEventKind.GoalChosen);
            Start(new[] { merged.Path }, goal);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            IsMerging = false;
            Log.Write("merge failed: " + exception.GetType().Name);
            ShowNotice(exception is CompressionException compression ? compression.Error.Message() : L.T("The files could not be combined."));
        }
    }
}
