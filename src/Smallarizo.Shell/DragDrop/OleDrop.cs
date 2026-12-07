using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Smallarizo.Shell;

public static unsafe partial class OleDrop
{
    static readonly StrategyBasedComWrappers Wrappers = new();
    static readonly Guid DropTargetId = new("00000122-0000-0000-C000-000000000046");
    static readonly Dictionary<nint, nint> Registered = [];

    [LibraryImport("ole32.dll")]
    private static partial int OleInitialize(nint reserved);

    [LibraryImport("ole32.dll")]
    private static partial int RegisterDragDrop(nint hwnd, nint target);

    [LibraryImport("ole32.dll")]
    private static partial int RevokeDragDrop(nint hwnd);

    public static bool Register(nint hwnd, IDropSink sink)
    {
        OleInitialize(0);
        var unknown = Wrappers.GetOrCreateComInterfaceForObject(new OleDropTarget(sink), CreateComInterfaceFlags.None);
        try
        {
            var iid = DropTargetId;
            if (Marshal.QueryInterface(unknown, in iid, out var target) != 0) return false;
            if (RegisterDragDrop(hwnd, target) != 0)
            {
                Marshal.Release(target);
                return false;
            }
            Registered[hwnd] = target;
            return true;
        }
        finally
        {
            Marshal.Release(unknown);
        }
    }

    public static void Revoke(nint hwnd)
    {
        if (!Registered.Remove(hwnd, out var target)) return;
        RevokeDragDrop(hwnd);
        Marshal.Release(target);
    }
}
