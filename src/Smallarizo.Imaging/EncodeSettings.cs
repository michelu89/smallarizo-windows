using Smallarizo.Core;

namespace Smallarizo.Imaging;

internal sealed record EncodeSettings(ImageKind Kind, bool Palettize, EncodeMetadata Metadata);
