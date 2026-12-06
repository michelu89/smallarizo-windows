using Smallarizo.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Smallarizo.Shell;

public sealed unsafe class EdgeHandle : NativeWindow, IDropSink
{
    const int MouseActivateNoActivate = 3;
    Smallarizo.Core.Rect frame;
    Smallarizo.Core.Rect handle;
    PanelPosition position = PanelPosition.Right;
    double scale = 1;
    bool handleVisible = true;
    bool hovering;
    bool rejecting;
    bool dark;
    uint accent = 0xFF0067C0;
    HWND tooltip;
    string tooltipText = "";

    public event Action? Clicked;
    public Func<DragContent, bool>? DragEnteredHandler { get; set; }
    public Action? DragLeftHandler { get; set; }
    public Func<DragContent, bool>? DroppedHandler { get; set; }

    public EdgeHandle(string accessibleName, string tooltipText)
    {
        Create(WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_NOACTIVATE,
            WINDOW_STYLE.WS_POPUP, accessibleName);
        OleDrop.Register(Handle, this);
        this.tooltipText = tooltipText;
        CreateTooltip();
    }

    public bool IsShown { get; private set; }

    public Smallarizo.Core.Rect Frame => frame;

    public void Configure(bool darkTheme, uint accentArgb)
    {
        dark = darkTheme;
        accent = accentArgb;
        Render();
    }

    public bool Rejecting
    {
        get => rejecting;
        set
        {
            if (rejecting == value) return;
            rejecting = value;
            Render();
        }
    }

    public void Place(PanelPosition newPosition, ScreenInfo screen, bool visibleHandle)
    {
        position = newPosition;
        scale = screen.Scale;
        handleVisible = visibleHandle;
        frame = PanelPlacement.CatchFrame(position, screen.WorkArea, scale, handleVisible).Integral();
        handle = PanelPlacement.HandleFrame(position, screen.WorkArea, scale);
        Render();
    }

    public void Show()
    {
        IsShown = true;
        PInvoke.SetWindowPos(Handle, Z.Topmost, (int)frame.X, (int)frame.Y, (int)frame.Width, (int)frame.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
    }

    public void Hide()
    {
        IsShown = false;
        PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_HIDE);
    }

    public void BringToFront()
    {
        if (IsShown) PInvoke.SetWindowPos(Handle, Z.Topmost, 0, 0, 0, 0, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE);
    }

    void CreateTooltip()
    {
        fixed (char* className = "tooltips_class32")
        {
            tooltip = PInvoke.CreateWindowEx(WINDOW_EX_STYLE.WS_EX_TOPMOST, new PCWSTR(className), (PCWSTR)null,
                WINDOW_STYLE.WS_POPUP | (WINDOW_STYLE)0x01 | (WINDOW_STYLE)0x02, 0, 0, 0, 0, Handle, default, PInvoke.GetModuleHandle((PCWSTR)null), null);
        }
        if (tooltip.IsNull) return;
        fixed (char* text = tooltipText)
        {
            var info = new TTTOOLINFOW
            {
                cbSize = (uint)sizeof(TTTOOLINFOW),
                uFlags = TOOLTIP_FLAGS.TTF_IDISHWND | TOOLTIP_FLAGS.TTF_SUBCLASS,
                hwnd = Handle,
                uId = (nuint)(nint)Handle.Value,
                lpszText = new PWSTR(text),
            };
            PInvoke.SendMessage(tooltip, PInvoke.TTM_ADDTOOLW, default, new LPARAM((nint)(&info)));
        }
    }

    void Render()
    {
        var width = (int)frame.Width;
        var height = (int)frame.Height;
        if (width <= 0 || height <= 0 || Handle.IsNull) return;
        var pixels = new uint[width * height];
        Array.Fill(pixels, 0x01000000u);
        if (handleVisible)
        {
            var hx = handle.X - frame.X;
            var hy = handle.Y - frame.Y;
            var vertical = position.HandleIsVertical();
            var backdrop = dark ? 0xB0303030u : 0xC8F3F3F3u;
            FillCapsule(pixels, width, height, hx + 0.5, hy + 0.5, handle.Width - 1, handle.Height - 1, backdrop);
            var thickness = (hovering ? 6 : 4) * scale;
            var length = (PanelPlacement.HandleLength - (hovering ? 8 : 16)) * scale;
            if (rejecting)
            {
                thickness *= 0.8;
                length *= 0.8;
            }
            var w = vertical ? thickness : length;
            var h = vertical ? length : thickness;
            var cx = hx + handle.Width / 2;
            var cy = hy + handle.Height / 2;
            var alpha = rejecting ? 0.5 : hovering ? 0.9 : 0.55;
            var color = rejecting ? 0xFF8A8A8Au : accent;
            FillCapsule(pixels, width, height, cx - w / 2, cy - h / 2, w, h, WithAlpha(color, alpha));
        }
        Present(pixels, width, height);
    }

    static uint WithAlpha(uint argb, double alpha) => ((uint)Math.Round(((argb >> 24) & 0xFF) * alpha) << 24) | (argb & 0x00FFFFFF);

    static void FillCapsule(uint[] pixels, int width, int height, double x, double y, double w, double h, uint argb)
    {
        var radius = Math.Min(w, h) / 2;
        var a = ((argb >> 24) & 0xFF) / 255.0;
        double r = (argb >> 16) & 0xFF, g = (argb >> 8) & 0xFF, b = argb & 0xFF;
        var x0 = Math.Max(0, (int)Math.Floor(x) - 1);
        var y0 = Math.Max(0, (int)Math.Floor(y) - 1);
        var x1 = Math.Min(width, (int)Math.Ceiling(x + w) + 1);
        var y1 = Math.Min(height, (int)Math.Ceiling(y + h) + 1);
        for (var py = y0; py < y1; py++)
        {
            for (var px = x0; px < x1; px++)
            {
                var qx = Math.Abs(px + 0.5 - (x + w / 2)) - (w / 2 - radius);
                var qy = Math.Abs(py + 0.5 - (y + h / 2)) - (h / 2 - radius);
                var outside = Math.Sqrt(Math.Max(qx, 0) * Math.Max(qx, 0) + Math.Max(qy, 0) * Math.Max(qy, 0)) + Math.Min(Math.Max(qx, qy), 0) - radius;
                var coverage = Math.Clamp(0.5 - outside, 0, 1) * a;
                if (coverage <= 0) continue;
                var index = py * width + px;
                var dst = pixels[index];
                var da = ((dst >> 24) & 0xFF) / 255.0;
                var inv = 1 - coverage;
                var outA = coverage + da * inv;
                var outR = r * coverage + ((dst >> 16) & 0xFF) * inv;
                var outG = g * coverage + ((dst >> 8) & 0xFF) * inv;
                var outB = b * coverage + (dst & 0xFF) * inv;
                pixels[index] = ((uint)Math.Round(Math.Max(outA * 255, 1)) << 24) | ((uint)Math.Round(outR) << 16) | ((uint)Math.Round(outG) << 8) | (uint)Math.Round(outB);
            }
        }
    }

    void Present(uint[] pixels, int width, int height)
    {
        var screen = PInvoke.GetDC(HWND.Null);
        var memory = PInvoke.CreateCompatibleDC(screen);
        var header = new BITMAPINFO();
        header.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
        header.bmiHeader.biWidth = width;
        header.bmiHeader.biHeight = -height;
        header.bmiHeader.biPlanes = 1;
        header.bmiHeader.biBitCount = 32;
        void* bits;
        var bitmap = PInvoke.CreateDIBSection(memory, &header, DIB_USAGE.DIB_RGB_COLORS, &bits, HANDLE.Null, 0);
        try
        {
            if (bitmap.IsNull) return;
            fixed (uint* source = pixels)
            {
                Buffer.MemoryCopy(source, bits, pixels.Length * 4L, pixels.Length * 4L);
            }
            var old = PInvoke.SelectObject(memory, bitmap);
            var size = new SIZE(width, height);
            var origin = new System.Drawing.Point(0, 0);
            var destination = new System.Drawing.Point((int)frame.X, (int)frame.Y);
            var blend = new BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
            PInvoke.UpdateLayeredWindow(Handle, screen, &destination, &size, memory, &origin, new COLORREF(0), &blend, UPDATE_LAYERED_WINDOW_FLAGS.ULW_ALPHA);
            PInvoke.SelectObject(memory, old);
        }
        finally
        {
            if (!bitmap.IsNull) PInvoke.DeleteObject(bitmap);
            PInvoke.DeleteDC(memory);
            PInvoke.ReleaseDC(HWND.Null, screen);
        }
    }

    private protected override LRESULT? OnMessage(uint message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
            case PInvoke.WM_MOUSEACTIVATE:
                return new LRESULT(MouseActivateNoActivate);
            case PInvoke.WM_MOUSEMOVE:
                if (!hovering)
                {
                    hovering = true;
                    var track = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE, hwndTrack = Handle };
                    PInvoke.TrackMouseEvent(ref track);
                    Render();
                }
                return new LRESULT(0);
            case PInvoke.WM_MOUSELEAVE:
                hovering = false;
                Render();
                return new LRESULT(0);
            case PInvoke.WM_LBUTTONUP:
                Clicked?.Invoke();
                return new LRESULT(0);
            case PInvoke.WM_SETCURSOR:
                PInvoke.SetCursor(PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_HAND));
                return new LRESULT(1);
        }
        return null;
    }

    bool IDropSink.DragEntered(DragContent content)
    {
        hovering = true;
        Render();
        return DragEnteredHandler?.Invoke(content) ?? false;
    }

    void IDropSink.DragLeft()
    {
        hovering = false;
        Render();
        DragLeftHandler?.Invoke();
    }

    bool IDropSink.Dropped(DragContent content)
    {
        hovering = false;
        Render();
        return DroppedHandler?.Invoke(content) ?? false;
    }

    public override void Dispose()
    {
        OleDrop.Revoke(Handle);
        if (!tooltip.IsNull) PInvoke.DestroyWindow(tooltip);
        base.Dispose();
    }
}
