using System.Runtime.InteropServices;

namespace Smallarizo.Imaging.Native;

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct SmzDecoded
{
    public int Width;
    public int Height;
    public int HasAlpha;
    public int Frames;
    public int Rotation;
    public int Mirror;
    public byte* Pixels;
    public byte* Icc;
    public nuint IccLength;
    public byte* Exif;
    public nuint ExifLength;
    public byte* Xmp;
    public nuint XmpLength;
}
