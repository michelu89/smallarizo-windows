using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Smallarizo.Shell;

[GeneratedComInterface]
[Guid("00000122-0000-0000-C000-000000000046")]
internal unsafe partial interface IOleDropTarget
{
    [PreserveSig]
    int DragEnter(nint dataObject, uint keyState, PointL point, uint* effect);

    [PreserveSig]
    int DragOver(uint keyState, PointL point, uint* effect);

    [PreserveSig]
    int DragLeave();

    [PreserveSig]
    int Drop(nint dataObject, uint keyState, PointL point, uint* effect);
}
