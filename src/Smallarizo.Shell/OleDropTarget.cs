using System.Runtime.InteropServices.Marshalling;

namespace Smallarizo.Shell;

[GeneratedComClass]
internal sealed unsafe partial class OleDropTarget(IDropSink sink) : IOleDropTarget
{
    const uint EffectNone = 0;
    const uint EffectCopy = 1;
    bool accepting;

    public int DragEnter(nint dataObject, uint keyState, PointL point, uint* effect)
    {
        accepting = sink.DragEntered(DataObjectReader.Read(dataObject, withData: false));
        *effect = accepting ? EffectCopy : EffectNone;
        return 0;
    }

    public int DragOver(uint keyState, PointL point, uint* effect)
    {
        *effect = accepting ? EffectCopy : EffectNone;
        return 0;
    }

    public int DragLeave()
    {
        accepting = false;
        sink.DragLeft();
        return 0;
    }

    public int Drop(nint dataObject, uint keyState, PointL point, uint* effect)
    {
        var accepted = accepting && sink.Dropped(DataObjectReader.Read(dataObject, withData: true));
        accepting = false;
        *effect = accepted ? EffectCopy : EffectNone;
        return 0;
    }
}
