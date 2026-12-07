namespace Smallarizo.Core;

public readonly record struct JobState(JobStatus Status, double Fraction = 0, JobResult? Result = null, CompressionError? Error = null)
{
    public static readonly JobState Queued = new(JobStatus.Queued);
    public static readonly JobState Downloading = new(JobStatus.Downloading);
    public static readonly JobState Cancelled = new(JobStatus.Cancelled);

    public static JobState Running(double fraction) => new(JobStatus.Running, fraction);

    public static JobState Finished(JobResult result) => new(JobStatus.Finished, 1, result);

    public static JobState Failed(CompressionError error) => new(JobStatus.Failed, 1, null, error);

    public bool IsTerminal => Status is JobStatus.Finished or JobStatus.Failed or JobStatus.Cancelled;

    public double Progress => Status switch
    {
        JobStatus.Queued or JobStatus.Downloading => 0,
        JobStatus.Running => Fraction,
        _ => 1,
    };
}
