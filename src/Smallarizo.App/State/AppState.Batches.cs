using Smallarizo.Core;

namespace Smallarizo.App;

public sealed partial class AppState
{
    public long? Target(Goal goal) => session.Target(goal);

    public void Cancel() => flow.Cancel();

    public void Clear() => flow.Clear();

    void LoadThumbnails(IEnumerable<Job> jobs)
    {
        var ids = jobs.Select(j => j.Id).ToHashSet();
        thumbnails.Request(Items.Where(i => ids.Contains(i.Id)));
    }

    void ForgetThumbnails() => thumbnails.Keep(Items.Concat(FormatUndo.Values));
}
