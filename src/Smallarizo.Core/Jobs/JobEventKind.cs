namespace Smallarizo.Core;

public enum JobEventKind
{
    Started,
    Downloading,
    Progress,
    Pages,
    Finished,
    Failed,
    Cancelled,
    BatchFinished,
}
