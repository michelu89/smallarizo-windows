namespace Smallarizo.App;

public sealed partial class AppState
{
    public IReadOnlyList<FileItem> MergeCandidates => session.MergeCandidates;

    public bool CanMerge => session.CanMerge;

    public IReadOnlyList<FileItem> MergeItems => session.MergeItems;

    public IReadOnlyList<Guid> MergeOrder => session.MergeOrder;

    public bool MergeFitsSize { get => session.MergeFitsSize; set => session.MergeFitsSize = value; }

    public bool IsMerging => session.IsMerging;

    public void RequestMerge()
    {
        flow.RequestMerge();
    }

    public void MoveMergeItem(Guid id, int delta) => session.MoveMergeItem(id, delta);

    public void MoveMergeItemTo(Guid id, int target) => session.MoveMergeItemTo(id, target);

    public void CancelMerge() => flow.CancelMerge();

    public MergeWarnings MergeWarnings => session.MergeWarnings;

    public async void CreateMergedPdf() => await flow.Merge(L.T("Combined") + ".pdf");
}
