using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Smallarizo.Shell;

public static class HotKeyChoices
{
    public static readonly HotKeyChoice[] All = Enum.GetValues<HotKeyChoice>();

    public static string RawValue(this HotKeyChoice choice) => choice switch
    {
        HotKeyChoice.Off => "off",
        HotKeyChoice.CtrlAltShiftK => "ctrlAltShiftK",
        HotKeyChoice.CtrlAltSpace => "ctrlAltSpace",
        _ => "ctrlAltS",
    };

    public static HotKeyChoice? Parse(string? raw) => All.Cast<HotKeyChoice?>().FirstOrDefault(c => c!.Value.RawValue() == raw);

    internal static (HOT_KEY_MODIFIERS Modifiers, uint Key)? Keys(this HotKeyChoice choice) => choice switch
    {
        HotKeyChoice.CtrlAltShiftK => (HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_ALT | HOT_KEY_MODIFIERS.MOD_SHIFT, 'K'),
        HotKeyChoice.CtrlAltSpace => (HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_ALT, 0x20),
        HotKeyChoice.CtrlAltS => (HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_ALT, 'S'),
        _ => null,
    };
}
