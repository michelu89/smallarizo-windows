namespace Smallarizo.Imaging.Metadata;

public sealed class ContainerMetadata
{
    public byte[]? Exif { get; set; }
    public byte[]? Icc { get; set; }
    public byte[]? Iptc { get; set; }
    public double? Dpi { get; set; }
    public bool IsAnimated { get; set; }
}
