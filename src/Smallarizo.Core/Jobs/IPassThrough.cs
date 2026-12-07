namespace Smallarizo.Core;

public interface IPassThrough
{
    Task<CompressionOutput> Keep(Job job, PassThroughReason reason, IReadOnlySet<ResultNote>? notes = null);
}
