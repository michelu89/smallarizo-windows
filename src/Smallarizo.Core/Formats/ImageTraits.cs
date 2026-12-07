namespace Smallarizo.Core;

public readonly record struct ImageTraits(bool HasAlpha, ContentClass Content, bool IsScreenshot = false, bool IsRetina = false);
