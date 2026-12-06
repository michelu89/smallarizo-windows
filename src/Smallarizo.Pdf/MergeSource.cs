using Smallarizo.Core;

namespace Smallarizo.Pdf;

public sealed record MergeSource(string Path, ImageKind Kind, string? Password = null);
