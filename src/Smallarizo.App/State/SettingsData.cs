namespace Smallarizo.App;

public sealed class SettingsData
{
    public bool AutoShowPanel { get; set; } = true;
    public string MailRecipient { get; set; } = "";
    public string TargetChoice { get; set; } = "twoMB";
    public double CustomTargetMB { get; set; } = 3;
    public string SaveMode { get; set; } = "temporaryOnly";
    public string HotKey { get; set; } = "ctrlAltShiftK";
    public long LifetimeSavedBytes { get; set; }
    public bool AutoScreenshots { get; set; }
    public string? ScreenshotFolder { get; set; }
    public string PanelPosition { get; set; } = "right";
    public bool ShowsEdgeHandle { get; set; } = true;
    public string ScreenMode { get; set; } = "followMouse";
    public string OutputPreference { get; set; } = "automatic";
    public string Language { get; set; } = "system";
    public string? OutputFolder { get; set; }
}
