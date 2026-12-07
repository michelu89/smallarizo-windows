using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Smallarizo.Shell;

public sealed unsafe class TrayHost : NativeWindow
{
    const uint CallbackMessage = PInvoke.WM_APP + 1;
    const uint IconId = 1;
    const int HotKeyId = 0x534D;
    readonly uint taskbarCreated;
    HICON icon;
    string tooltip = "Smallarizo";
    bool added;

    public event Action<int, int>? Activated;
    public event Action<int, int>? ContextRequested;
    public event Action? HotKeyPressed;
    public event Action? DisplayChanged;
    public event Action? ThemeChanged;

    public TrayHost()
    {
        Create(WINDOW_EX_STYLE.WS_EX_TOOLWINDOW, WINDOW_STYLE.WS_POPUP, "Smallarizo");
        fixed (char* name = "TaskbarCreated")
        {
            taskbarCreated = PInvoke.RegisterWindowMessage(new PCWSTR(name));
        }
    }

    public static bool TaskbarUsesLightTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int value && value != 0;
    }

    public void Show(string iconPath, string text)
    {
        tooltip = text;
        SetIcon(iconPath);
        Add();
    }

    public void SetIcon(string iconPath)
    {
        var size = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSMICON);
        fixed (char* path = iconPath)
        {
            var loaded = PInvoke.LoadImage(HINSTANCE.Null, new PCWSTR(path), GDI_IMAGE_TYPE.IMAGE_ICON, size, size, IMAGE_FLAGS.LR_LOADFROMFILE);
            if (loaded.IsNull) return;
            if (!icon.IsNull) PInvoke.DestroyIcon(icon);
            icon = new HICON(loaded.Value);
        }
        if (added) Notify(NOTIFY_ICON_MESSAGE.NIM_MODIFY);
    }

    void Add()
    {
        added = Notify(NOTIFY_ICON_MESSAGE.NIM_ADD);
        if (!added) return;
        var data = Data();
        data.Anonymous.uVersion = PInvoke.NOTIFYICON_VERSION_4;
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_SETVERSION, &data);
    }

    NOTIFYICONDATAW Data()
    {
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = Handle,
            uID = IconId,
            uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP | NOTIFY_ICON_DATA_FLAGS.NIF_SHOWTIP,
            uCallbackMessage = CallbackMessage,
            hIcon = icon,
        };
        var tip = tooltip.AsSpan(0, Math.Min(tooltip.Length, 127));
        tip.CopyTo(data.szTip.AsSpan());
        return data;
    }

    bool Notify(NOTIFY_ICON_MESSAGE message)
    {
        var data = Data();
        return PInvoke.Shell_NotifyIcon(message, &data);
    }

    public Smallarizo.Core.Rect? IconRect()
    {
        var identifier = new NOTIFYICONIDENTIFIER { cbSize = (uint)sizeof(NOTIFYICONIDENTIFIER), hWnd = Handle, uID = IconId };
        if (PInvoke.Shell_NotifyIconGetRect(in identifier, out var rect).Failed) return null;
        return new Smallarizo.Core.Rect(rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top);
    }

    public bool RegisterHotKey(HotKeyChoice choice)
    {
        PInvoke.UnregisterHotKey(Handle, HotKeyId);
        if (choice.Keys() is not var (modifiers, key)) return true;
        return PInvoke.RegisterHotKey(Handle, HotKeyId, modifiers | HOT_KEY_MODIFIERS.MOD_NOREPEAT, key);
    }

    public int ShowMenu(IReadOnlyList<TrayMenuItem> items, int x, int y)
    {
        var menu = PInvoke.CreatePopupMenu();
        try
        {
            foreach (var item in items)
            {
                fixed (char* title = item.Title)
                {
                    PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, (nuint)item.Id, new PCWSTR(title));
                }
            }
            PInvoke.SetForegroundWindow(Handle);
            var chosen = PInvoke.TrackPopupMenuEx(menu, (uint)(TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON | TRACK_POPUP_MENU_FLAGS.TPM_BOTTOMALIGN), x, y, Handle, null);
            PInvoke.PostMessage(Handle, PInvoke.WM_NULL, default, default);
            return chosen.Value;
        }
        finally
        {
            PInvoke.DestroyMenu(menu);
        }
    }

    private protected override LRESULT? OnMessage(uint message, WPARAM wParam, LPARAM lParam)
    {
        if (message == taskbarCreated && taskbarCreated != 0)
        {
            Add();
            return new LRESULT(0);
        }
        switch (message)
        {
            case CallbackMessage:
                var x = LowWord((nint)wParam.Value);
                var y = HighWord((nint)wParam.Value);
                switch ((uint)LowWord(lParam.Value))
                {
                    case PInvoke.NIN_SELECT:
                    case PInvoke.NIN_SELECT | 1:
                        Activated?.Invoke(x, y);
                        break;
                    case PInvoke.WM_CONTEXTMENU:
                        ContextRequested?.Invoke(x, y);
                        break;
                }
                return new LRESULT(0);
            case PInvoke.WM_HOTKEY:
                if ((int)wParam.Value == HotKeyId) HotKeyPressed?.Invoke();
                return new LRESULT(0);
            case PInvoke.WM_DISPLAYCHANGE:
            case PInvoke.WM_DPICHANGED:
                DisplayChanged?.Invoke();
                return null;
            case PInvoke.WM_SETTINGCHANGE:
                var area = lParam.Value == 0 ? null : new string((char*)lParam.Value);
                if (area == "ImmersiveColorSet") ThemeChanged?.Invoke();
                if ((uint)wParam.Value == (uint)SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETWORKAREA) DisplayChanged?.Invoke();
                return null;
        }
        return null;
    }

    public override void Dispose()
    {
        if (added) Notify(NOTIFY_ICON_MESSAGE.NIM_DELETE);
        added = false;
        if (!Handle.IsNull) PInvoke.UnregisterHotKey(Handle, HotKeyId);
        if (!icon.IsNull) PInvoke.DestroyIcon(icon);
        icon = default;
        base.Dispose();
    }
}
