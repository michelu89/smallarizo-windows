using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Smallarizo.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Smallarizo.Shell;

public static unsafe class Screens
{
    public const int AutoHideInset = 2;

    public static List<ScreenInfo> All()
    {
        var list = new List<ScreenInfo>();
        var handle = GCHandle.Alloc(list);
        try
        {
            PInvoke.EnumDisplayMonitors(HDC.Null, null, &Collect, (nint)handle);
        }
        finally
        {
            handle.Free();
        }
        return list;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static BOOL Collect(HMONITOR monitor, HDC dc, Windows.Win32.Foundation.RECT* clip, LPARAM data)
    {
        var list = (List<ScreenInfo>)GCHandle.FromIntPtr(data.Value).Target!;
        if (Describe(monitor) is ScreenInfo info) list.Add(info);
        return true;
    }

    static ScreenInfo? Describe(HMONITOR monitor)
    {
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (!PInvoke.GetMonitorInfo(monitor, &info)) return null;
        uint dpiX = 96;
        PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out dpiX, out _);
        var bounds = ToRect(info.rcMonitor);
        var work = ToRect(info.rcWork);
        work = InsetForAutoHide(info.rcMonitor, work);
        return new ScreenInfo(bounds, work, dpiX / 96.0, (info.dwFlags & PInvoke.MONITORINFOF_PRIMARY) != 0, (nint)monitor.Value);
    }

    static Smallarizo.Core.Rect ToRect(Windows.Win32.Foundation.RECT r) => new(r.left, r.top, r.right - r.left, r.bottom - r.top);

    static Smallarizo.Core.Rect InsetForAutoHide(Windows.Win32.Foundation.RECT monitor, Smallarizo.Core.Rect work)
    {
        double left = work.Left, top = work.Top, right = work.Right, bottom = work.Bottom;
        foreach (var edge in new[] { PInvoke.ABE_LEFT, PInvoke.ABE_TOP, PInvoke.ABE_RIGHT, PInvoke.ABE_BOTTOM })
        {
            var data = new APPBARDATA { cbSize = (uint)sizeof(APPBARDATA), uEdge = edge, rc = monitor };
            if (PInvoke.SHAppBarMessage(PInvoke.ABM_GETAUTOHIDEBAREX, ref data) == 0) continue;
            switch (edge)
            {
                case PInvoke.ABE_LEFT: left = Math.Max(left, monitor.left + AutoHideInset); break;
                case PInvoke.ABE_TOP: top = Math.Max(top, monitor.top + AutoHideInset); break;
                case PInvoke.ABE_RIGHT: right = Math.Min(right, monitor.right - AutoHideInset); break;
                default: bottom = Math.Min(bottom, monitor.bottom - AutoHideInset); break;
            }
        }
        return new Smallarizo.Core.Rect(left, top, right - left, bottom - top);
    }

    public static (int X, int Y) Cursor()
    {
        PInvoke.GetCursorPos(out var point);
        return (point.X, point.Y);
    }

    public static ScreenInfo? Choose(PanelScreenMode mode)
    {
        var screens = All();
        if (screens.Count == 0) return null;
        var (x, y) = Cursor();
        var primary = Math.Max(0, screens.FindIndex(s => s.IsPrimary));
        var index = PanelPlacement.ScreenIndex(mode, x, y, screens.Select(s => s.Bounds).ToList(), primary);
        return index is int i ? screens[i] : screens[primary];
    }

    public static ScreenInfo? Matching(Smallarizo.Core.Rect bounds) => All().Cast<ScreenInfo?>().FirstOrDefault(s => s!.Value.Bounds == bounds);

    public static bool ForegroundIsFullscreen(ScreenInfo screen)
    {
        var foreground = PInvoke.GetForegroundWindow();
        if (foreground.IsNull || foreground == PInvoke.GetShellWindow() || foreground == PInvoke.GetDesktopWindow()) return false;
        if (!PInvoke.GetWindowRect(foreground, out var rect)) return false;
        var className = ClassName(foreground);
        if (className is "WorkerW" or "Progman") return false;
        return rect.left <= screen.Bounds.Left && rect.top <= screen.Bounds.Top
            && rect.right >= screen.Bounds.Right && rect.bottom >= screen.Bounds.Bottom;
    }

    static string ClassName(HWND hwnd)
    {
        var buffer = stackalloc char[64];
        var length = PInvoke.GetClassName(hwnd, buffer, 64);
        return new string(buffer, 0, Math.Max(0, length));
    }

    public static bool AnimationsEnabled()
    {
        BOOL enabled = true;
        PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETCLIENTAREAANIMATION, 0, &enabled, 0);
        return enabled;
    }
}
