namespace Smallarizo.Core;

public sealed class RawPassThrough : IPassThrough
{
    public static readonly RawPassThrough Instance = new();

    public async Task<CompressionOutput> Keep(Job job, PassThroughReason reason, IReadOnlySet<ResultNote>? notes = null) =>
        new(await ReadOriginal(job.SourcePath).ConfigureAwait(false), job.Kind, reason, notes: notes);

    public static async Task<byte[]> ReadOriginal(string path)
    {
        try
        {
            return await File.ReadAllBytesAsync(path).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new CompressionException(CompressionError.Unreadable);
        }
    }
}
