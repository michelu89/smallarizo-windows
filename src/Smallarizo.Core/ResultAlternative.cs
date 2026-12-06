namespace Smallarizo.Core;

public sealed record ResultAlternative(string OutputPath, ImageKind OutputKind, long OutputBytes, QualityLevel Level);
