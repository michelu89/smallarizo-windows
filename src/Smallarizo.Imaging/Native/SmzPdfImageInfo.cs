using System.Runtime.InteropServices;

namespace Smallarizo.Imaging.Native;

[StructLayout(LayoutKind.Sequential)]
internal struct SmzPdfImageInfo
{
    public int Width;
    public int Height;
    public int BitsPerComponent;
    public int Components;
    public int KeepUntouched;
    public int IsJpeg;
    public int IsIcc;
    public int HasSmask;
    public int SmaskWidth;
    public int SmaskHeight;
    public double EffectiveDpi;
    public long EncodedLength;
}
