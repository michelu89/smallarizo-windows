namespace Smallarizo.Imaging.Metadata;

public sealed record ExifEntry(ushort Tag, ushort Type, uint Count, byte[] Value);
