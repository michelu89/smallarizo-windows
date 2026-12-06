namespace Smallarizo.Core;

public interface ICompressionEngine
{
    bool Supports(ImageKind kind);

    Task<CompressionOutput> CompressAsync(Job job, Action<double> progress, Action<int, int> pages, CancellationToken cancellation);
}
