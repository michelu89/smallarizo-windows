using Smallarizo.Core;
using Smallarizo.Shell;
using Smallarizo.Storage;

namespace Smallarizo.App;

public sealed class AppSettings : ISessionSettings
{
    readonly SettingsFile<SettingsData> file;

    public AppSettings(string? filePath = null)
    {
        file = new SettingsFile<SettingsData>(filePath ?? Path.Combine(AppFolders.Data, "Settings.json"), AppJson.Default.SettingsData);
        file.Changed += key => Changed?.Invoke(key);
        LaunchLanguage = AppLanguageValue;
    }

    SettingsData data => file.Data;

    public event Action<string>? Changed;

    public void Update(Action change) => file.Update(change);

    void Set(Action change, [System.Runtime.CompilerServices.CallerMemberName] string key = "") => file.Set(key, _ => change());

    public bool AutoShowPanel { get => data.AutoShowPanel; set => Set(() => data.AutoShowPanel = value); }
    public string MailRecipient { get => data.MailRecipient; set => Set(() => data.MailRecipient = value); }

    public TargetSizeChoice TargetChoice
    {
        get => TargetSizes.Parse(data.TargetChoice) ?? TargetSizeChoice.TwoMB;
        set => Set(() => data.TargetChoice = value.RawValue());
    }

    public double CustomTargetMB { get => data.CustomTargetMB; set => Set(() => data.CustomTargetMB = Math.Clamp(value, 0.1, 100)); }

    public SaveMode SaveMode
    {
        get => data.SaveMode switch { "nextToOriginal" => SaveMode.NextToOriginal, "toFolder" => SaveMode.ToFolder, _ => SaveMode.TemporaryOnly };
        set => Set(() => data.SaveMode = value switch { SaveMode.NextToOriginal => "nextToOriginal", SaveMode.ToFolder => "toFolder", _ => "temporaryOnly" });
    }

    public HotKeyChoice HotKey { get => HotKeyChoices.Parse(data.HotKey) ?? HotKeyChoice.CtrlAltShiftK; set => Set(() => data.HotKey = value.RawValue()); }

    public long LifetimeSavedBytes => data.LifetimeSavedBytes;

    public bool AutoScreenshots { get => data.AutoScreenshots; set => Set(() => data.AutoScreenshots = value); }

    public string? ScreenshotFolder { get => data.ScreenshotFolder; set => Set(() => data.ScreenshotFolder = value); }

    public PanelPosition PanelPosition
    {
        get => PanelPositions.Parse(data.PanelPosition) ?? PanelPosition.Right;
        set => Set(() => data.PanelPosition = value.RawValue());
    }

    public bool ShowsEdgeHandle { get => data.ShowsEdgeHandle; set => Set(() => data.ShowsEdgeHandle = value); }

    public PanelScreenMode ScreenMode
    {
        get => data.ScreenMode == "main" ? PanelScreenMode.Main : PanelScreenMode.FollowMouse;
        set => Set(() => data.ScreenMode = value == PanelScreenMode.Main ? "main" : "followMouse");
    }

    public OutputPreference OutputPreference
    {
        get => data.OutputPreference switch { "keepOriginal" => OutputPreference.KeepOriginal, "webp" => OutputPreference.Webp, _ => OutputPreference.Automatic };
        set => Set(() => data.OutputPreference = value switch { OutputPreference.KeepOriginal => "keepOriginal", OutputPreference.Webp => "webp", _ => "automatic" });
    }

    public AppLanguage AppLanguageValue
    {
        get => data.Language switch { "de" => AppLanguage.De, "en" => AppLanguage.En, _ => AppLanguage.System };
        set => Set(() => data.Language = value switch { AppLanguage.De => "de", AppLanguage.En => "en", _ => "system" });
    }

    public AppLanguage LaunchLanguage { get; }

    public bool NeedsRestartForLanguage => AppLanguageValue != LaunchLanguage;

    public string ResolvedLanguage => AppLanguageValue switch
    {
        AppLanguage.De => "de-DE",
        AppLanguage.En => "en-US",
        _ => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? "de-DE" : "en-US",
    };

    public string? OutputFolder { get => data.OutputFolder; set => Set(() => data.OutputFolder = value); }

    public long TargetBytes => TargetChoice.Bytes(CustomTargetMB);

    public string? TrimmedRecipient => string.IsNullOrWhiteSpace(MailRecipient) ? null : MailRecipient.Trim();

    public void AddSavings(long bytes)
    {
        if (bytes == 0) return;
        Set(() => data.LifetimeSavedBytes = Math.Max(0, data.LifetimeSavedBytes + bytes), nameof(LifetimeSavedBytes));
    }
}
