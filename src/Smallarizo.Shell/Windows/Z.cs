using Windows.Win32.Foundation;

namespace Smallarizo.Shell;

static class Z
{
    public static readonly HWND Topmost = new(-1);
    public static readonly HWND NoTopmost = new(-2);
    public static readonly HWND Top = new(0);
}
