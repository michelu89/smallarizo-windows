namespace Smallarizo.Core;

public sealed class CompressionException(CompressionError error) : Exception(error.ToString())
{
    public CompressionError Error { get; } = error;
}
