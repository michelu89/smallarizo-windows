using Smallarizo.Core;

namespace Smallarizo.App;

public sealed partial class AppState
{
    public void Remove(Guid itemId) => flow.Remove(itemId);

    public void RemoveAll() => flow.RemoveAll();

    public void OpenPreview(JobResult result) => ComparisonRequested?.Invoke(result, false);

    public void OpenComparison(JobResult? result = null)
    {
        result ??= Results.FirstOrDefault(r => r.PassThrough == null) ?? Results.FirstOrDefault();
        if (result != null) ComparisonRequested?.Invoke(result, true);
    }

    public void Unlock(Guid itemId, string password) => session.Unlock(itemId, password);

    public bool CanKeepOriginalFormat(JobResult result) => session.CanKeepOriginalFormat(result);

    public void KeepOriginalFormat(Guid itemId) => session.KeepOriginalFormat(itemId);

    public void UndoKeepOriginal(Guid itemId) => session.UndoKeepOriginal(itemId);

    public void SwapQuality(Guid itemId) => session.SwapQuality(itemId);

    public ItemOffers Offers(FileItem item) => session.Offers(item);

    public CardFacts Card(FileItem item, bool showsDescription) => session.Card(item, showsDescription);

    public long? TargetLimit(FileItem item) => session.TargetLimit(item);
}
