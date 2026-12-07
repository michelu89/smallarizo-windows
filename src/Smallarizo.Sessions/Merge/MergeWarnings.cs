using Smallarizo.Core;

namespace Smallarizo.Sessions;

public sealed class MergeWarnings
{
    public int Signed { get; }
    public int Encrypted { get; }
    public int Animated { get; }

    public MergeWarnings(IEnumerable<JobResult> results)
    {
        foreach (var result in results)
        {
            if (result.PassThrough == PassThroughReason.SignedPdf) Signed++;
            if (result.Notes.Contains(ResultNote.StillEncrypted)) Encrypted++;
            if (result.PassThrough == PassThroughReason.Animated) Animated++;
        }
    }
}
