using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Smallarizo.Shell;

public abstract unsafe class NativeWindow : IDisposable
{
    const string ClassName = "Smallarizo.ShellWindow";
    static readonly Dictionary<nint, NativeWindow> Live = [];
    static bool registered;
    [ThreadStatic] static NativeWindow? creating;

    internal HWND Handle { get; private set; }

    public nint WindowHandle => (nint)Handle.Value;

    public static Action<Exception>? ErrorSink { get; set; }

    private protected void Create(WINDOW_EX_STYLE exStyle, WINDOW_STYLE style, string title, int x = 0, int y = 0, int width = 0, int height = 0)
    {
        Register();
        creating = this;
        fixed (char* className = ClassName)
        fixed (char* name = title)
        {
            Handle = PInvoke.CreateWindowEx(exStyle, new PCWSTR(className), new PCWSTR(name), style, x, y, width, height,
                HWND.Null, default, PInvoke.GetModuleHandle((PCWSTR)null), null);
        }
        creating = null;
        if (Handle.IsNull) throw new InvalidOperationException("window could not be created");
        Live[Handle] = this;
    }

    static void Register()
    {
        if (registered) return;
        fixed (char* className = ClassName)
        {
            var info = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &Procedure,
                hInstance = PInvoke.GetModuleHandle((PCWSTR)null),
                lpszClassName = new PCWSTR(className),
                hCursor = PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_ARROW),
            };
            PInvoke.RegisterClassEx(&info);
        }
        registered = true;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static LRESULT Procedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            if (!Live.TryGetValue(hwnd, out var window))
            {
                window = creating;
                if (window != null && window.Handle.IsNull) window.Handle = hwnd;
            }
            if (window != null)
            {
                var result = window.OnMessage(message, wParam, lParam);
                if (result is LRESULT handled) return handled;
            }
        }
        catch (Exception exception)
        {
            ErrorSink?.Invoke(exception);
        }
        return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
    }

    private protected abstract LRESULT? OnMessage(uint message, WPARAM wParam, LPARAM lParam);

    public virtual void Dispose()
    {
        if (Handle.IsNull) return;
        Live.Remove(Handle);
        PInvoke.DestroyWindow(Handle);
        Handle = HWND.Null;
        GC.SuppressFinalize(this);
    }

    protected static int LowWord(nint value) => (short)(value & 0xFFFF);

    protected static int HighWord(nint value) => (short)((value >> 16) & 0xFFFF);
}
