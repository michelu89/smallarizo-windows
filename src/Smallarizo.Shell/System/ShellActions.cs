using System.Diagnostics;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.Shell.Common;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Smallarizo.Shell;

public static unsafe partial class ShellActions
{
    const int NoPackage = 15700;

    public static bool IsPackaged
    {
        get
        {
            uint length = 0;
            return PInvoke.GetCurrentPackageFullName(ref length, null) != (WIN32_ERROR)NoPackage;
        }
    }

    public static void RevealInExplorer(IEnumerable<string> paths)
    {
        foreach (var group in paths.Where(File.Exists).GroupBy(p => Path.GetDirectoryName(p) ?? ""))
        {
            if (!Parse(group.Key, out var folder)) continue;
            var items = new List<nint>();
            try
            {
                foreach (var path in group)
                {
                    if (Parse(path, out var item)) items.Add(item);
                }
                var array = items.ToArray();
                fixed (nint* pointer = array)
                {
                    PInvoke.SHOpenFolderAndSelectItems((ITEMIDLIST*)folder, (uint)array.Length, (ITEMIDLIST**)pointer, 0);
                }
            }
            finally
            {
                foreach (var item in items) PInvoke.ILFree((ITEMIDLIST*)item);
                PInvoke.ILFree((ITEMIDLIST*)folder);
            }
        }
    }

    static bool Parse(string path, out nint list)
    {
        ITEMIDLIST* pointer = null;
        fixed (char* name = path)
        {
            var result = PInvoke.SHParseDisplayName(new PCWSTR(name), null, &pointer, 0, null);
            list = (nint)pointer;
            return result.Succeeded && pointer != null;
        }
    }

    public static void Open(string path)
    {
        if (Directory.Exists(path) || File.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunValue = "Smallarizo";

    public static bool RunAtLogin
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunValue) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(RunValue, $"\"{Environment.ProcessPath}\" --background");
            else key.DeleteValue(RunValue, false);
        }
    }

    public static void MakeToolWindow(nint hwnd, bool topmost, bool noActivate)
    {
        var handle = new HWND(hwnd);
        var ex = (WINDOW_EX_STYLE)(uint)PInvoke.GetWindowLongPtr(handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        ex |= WINDOW_EX_STYLE.WS_EX_TOOLWINDOW;
        ex &= ~WINDOW_EX_STYLE.WS_EX_APPWINDOW;
        if (topmost) ex |= WINDOW_EX_STYLE.WS_EX_TOPMOST;
        if (noActivate) ex |= WINDOW_EX_STYLE.WS_EX_NOACTIVATE;
        else ex &= ~WINDOW_EX_STYLE.WS_EX_NOACTIVATE;
        PInvoke.SetWindowLongPtr(handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, (nint)(uint)ex);
        PInvoke.SetWindowPos(handle, topmost ? Z.Topmost : Z.NoTopmost, 0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED);
    }

    public static void RemoveFrame(nint hwnd)
    {
        var handle = new HWND(hwnd);
        var style = (WINDOW_STYLE)(uint)PInvoke.GetWindowLongPtr(handle, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
        style &= ~(WINDOW_STYLE.WS_CAPTION | WINDOW_STYLE.WS_SYSMENU | WINDOW_STYLE.WS_THICKFRAME | WINDOW_STYLE.WS_MINIMIZEBOX | WINDOW_STYLE.WS_MAXIMIZEBOX);
        style |= WINDOW_STYLE.WS_POPUP;
        PInvoke.SetWindowLongPtr(handle, WINDOW_LONG_PTR_INDEX.GWL_STYLE, (nint)(uint)style);
        PInvoke.SetWindowPos(handle, HWND.Null, 0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED);
    }

    public static void SetNoActivate(nint hwnd, bool noActivate)
    {
        var handle = new HWND(hwnd);
        var ex = (WINDOW_EX_STYLE)(uint)PInvoke.GetWindowLongPtr(handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        ex = noActivate ? ex | WINDOW_EX_STYLE.WS_EX_NOACTIVATE : ex & ~WINDOW_EX_STYLE.WS_EX_NOACTIVATE;
        PInvoke.SetWindowLongPtr(handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, (nint)(uint)ex);
    }

    public static void RoundCorners(nint hwnd)
    {
        var preference = DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND;
        PInvoke.DwmSetWindowAttribute(new HWND(hwnd), DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &preference, sizeof(DWM_WINDOW_CORNER_PREFERENCE));
    }

    public static void ShowWithoutActivating(nint hwnd, bool topmost)
    {
        PInvoke.SetWindowPos(new HWND(hwnd), topmost ? Z.Topmost : Z.Top, 0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
    }

    public static void MoveWindow(nint hwnd, int x, int y, int width, int height)
    {
        PInvoke.SetWindowPos(new HWND(hwnd), HWND.Null, x, y, width, height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    public static void Hide(nint hwnd) => PInvoke.ShowWindow(new HWND(hwnd), SHOW_WINDOW_CMD.SW_HIDE);

    public static bool IsVisible(nint hwnd) => PInvoke.IsWindowVisible(new HWND(hwnd));

    public static void Activate(nint hwnd) => PInvoke.SetForegroundWindow(new HWND(hwnd));

    public static bool IsForeground(nint hwnd) => PInvoke.GetForegroundWindow() == new HWND(hwnd);

    public static double ScaleFor(nint hwnd) => PInvoke.GetDpiForWindow(new HWND(hwnd)) / 96.0;

    public static bool MouseButtonDown() =>
        (PInvoke.GetAsyncKeyState(0x01) & 0x8000) != 0 || (PInvoke.GetAsyncKeyState(0x02) & 0x8000) != 0;
}
