namespace Smallarizo.Core;

public readonly record struct JobEvent(
    JobEventKind Kind, Guid JobId, double Fraction = 0, int Current = 0, int Total = 0, JobResult? Result = null,
    CompressionError? Error = null);
