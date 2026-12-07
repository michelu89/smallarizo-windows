using System.Reflection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Smallarizo.Core;
using Smallarizo.Shell;
using Smallarizo.Storage;
using Windows.ApplicationModel.Activation;
using Windows.Storage;

namespace Smallarizo.App;

public partial class App : Application
{
    readonly string[] launchArgs;
    AppSettings settings = null!;
    AppState state = null!;
    PanelWindow panel = null!;
    TrayHost tray = null!;
    TrayWindow? trayWindow;

    TrayWindow Tray => trayWindow ??= new TrayWindow(state, OpenSettings, () => _ = Quit());
    SettingsWindow? settingsWindow;
    ScreenshotWatcher watcher = null!;
    HotKeyChoice registeredHotKey = HotKeyChoice.Off;

    public static DispatcherQueue? Dispatcher { get; private set; }

    public static nint OwnerHandle { get; private set; }

    public static bool AnimationsEnabled { get; private set; } = true;

    public static string Version
    {
        get
        {
            var assembly = typeof(App).Assembly;
            var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "1.0.0";
            var plus = informational.IndexOf('+');
            return plus > 0 ? informational[..plus] : informational;
        }
    }

    public static string VersionText => $"{Version} ({System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()})";

    public App(string[] args)
    {
        launchArgs = args;
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            Log.Write("unhandled: " + e.Exception);
            e.Handled = true;
        };
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        Dispatcher = DispatcherQueue.GetForCurrentThread();
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        var selfTest = Array.IndexOf(launchArgs, "--selftest");
        if (selfTest >= 0 && selfTest + 1 < launchArgs.Length)
        {
            L.Initialize("de-DE");
            _ = RunSelfTest(launchArgs[selfTest + 1]);
            return;
        }
#if SMZ_DIAGNOSTICS
        var snapshot = Array.IndexOf(launchArgs, "--snapshots");
        if (snapshot >= 0 && snapshot + 1 < launchArgs.Length)
        {
            _ = RunSnapshots(launchArgs[snapshot + 1]);
            return;
        }
        var websiteShots = Array.IndexOf(launchArgs, "--website-shots");
        if (websiteShots >= 0 && websiteShots + 1 < launchArgs.Length)
        {
            _ = RunWebsiteShots(launchArgs[websiteShots + 1]);
            return;
        }
#endif
        settings = new AppSettings();
        L.Initialize(settings.ResolvedLanguage);
        AnimationsEnabled = Screens.AnimationsEnabled();
        Log.Write("launch " + VersionText);
        _ = Task.Run(StartupCleanup);

        state = new AppState(settings);
        panel = new PanelWindow(state, Dispatcher);
        OwnerHandle = panel.WindowHandle;
        state.ComparisonRequested += (result, zoom) => LoupeWindow.Show(result, zoom);
        state.Announce += Announce;

        tray = new TrayHost();
        tray.Show(TrayIconPath(), "Smallarizo");
        tray.Activated += (_, _) => Tray.Toggle(tray.IconRect());
        tray.ContextRequested += ShowTrayMenu;
        tray.HotKeyPressed += panel.ToggleAtCursor;
        tray.DisplayChanged += () =>
        {
            AnimationsEnabled = Screens.AnimationsEnabled();
            panel.LayoutChanged();
        };
        tray.ThemeChanged += () =>
        {
            tray.SetIcon(TrayIconPath());
            panel.ApplyTheme();
            AnimationsEnabled = Screens.AnimationsEnabled();
        };
        ApplyHotKey();
        settings.Changed += key =>
        {
            if (key == nameof(AppSettings.HotKey)) Dispatcher.TryEnqueue(ApplyHotKey);
        };

        watcher = new ScreenshotWatcher(state, Dispatcher);
        state.ScreenshotWatcher = watcher;
        watcher.ResumeIfEnabled();
        state.ReloadHistory();
        _ = Autostart.Refresh();

        if (Program.Instance != null) Program.Instance.Activated += (_, activation) => Dispatcher.TryEnqueue(() => HandleActivation(activation, true));
        HandleActivation(AppInstance.GetCurrent().GetActivatedEventArgs(), false);
#if SMZ_DIAGNOSTICS
        if (Array.IndexOf(launchArgs, "--quit-after-start") >= 0)
            Dispatcher.RunAfter(TimeSpan.FromSeconds(3), () => _ = Quit());
#endif
        Log.Write($"ready after {(DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMilliseconds:0} ms");
    }

    async Task RunSelfTest(string folder)
    {
        try
        {
            var ok = await SelfTest.Run(folder);
            Environment.Exit(ok ? 0 : 1);
        }
        catch (Exception exception)
        {
            File.WriteAllText(Path.Combine(folder, "selftest.txt"), exception.ToString());
            Environment.Exit(2);
        }
    }

#if SMZ_DIAGNOSTICS
    async Task RunSnapshots(string folder)
    {
        await Snapshots.Run(folder);
        Environment.Exit(0);
    }

    async Task RunWebsiteShots(string folder)
    {
        await WebsiteShots.Run(folder);
        Environment.Exit(0);
    }
#endif

    static void StartupCleanup()
    {
        try
        {
            Cleanup.Tidy();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Write("cleanup failed: " + exception.GetType().Name);
        }
    }

    static string TrayIconPath() =>
        Path.Combine(AppContext.BaseDirectory, "Assets", TrayHost.TaskbarUsesLightTheme() ? "TrayLight.ico" : "TrayDark.ico");

    void ApplyHotKey()
    {
        var choice = settings.HotKey;
        if (choice == registeredHotKey) return;
        registeredHotKey = choice;
        if (!tray.RegisterHotKey(choice) && choice != HotKeyChoice.Off)
        {
            Log.Write("hotkey unavailable");
            state.Notice = L.T("The keyboard shortcut is already used by another app.");
            state.Notify();
        }
    }

    void Announce(string message)
    {
        Log.Write("announce");
        panel.Announce(message);
    }

    void ShowTrayMenu(int x, int y)
    {
        trayWindow?.Hide();
        var choice = tray.ShowMenu(new[] { new TrayMenuItem(1, L.T("Choose files…")), new TrayMenuItem(4, L.T("Choose folders…")), new TrayMenuItem(2, L.T("Settings…")), new TrayMenuItem(0, ""), new TrayMenuItem(3, L.T("Quit")) }, x, y);
        switch (choice)
        {
            case 1:
                state.ChooseFilesThenGoal();
                break;
            case 2:
                OpenSettings();
                break;
            case 4:
                state.ChooseFoldersThenGoal();
                break;
            case 3:
                _ = Quit();
                break;
        }
    }

    void OpenSettings()
    {
        settingsWindow ??= new SettingsWindow(state, () => _ = Quit());
        settingsWindow.Show();
    }

    void HandleActivation(AppActivationArguments activation, bool redirected)
    {
        try
        {
            switch (activation.Kind)
            {
                case ExtendedActivationKind.File when activation.Data is IFileActivatedEventArgs files:
                    var paths = files.Files.OfType<IStorageItem>().Select(f => f.Path).Where(p => !string.IsNullOrEmpty(p)).ToList();
                    Log.Write($"open with: {paths.Count} items");
                    if (paths.Count > 0) state.ReceiveExternal(paths);
                    return;
                case ExtendedActivationKind.StartupTask:
                    return;
                case ExtendedActivationKind.Launch when activation.Data is ILaunchActivatedEventArgs launch:
                    var parts = CommandLine.Split(launch.Arguments ?? "").ToList();
                    if (parts.Count > 0 && parts[0].EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) parts.RemoveAt(0);
                    if (!redirected && parts.Count == 0) parts = [.. launchArgs];
                    HandleCommand(CommandLine.Parse(parts), redirected);
                    return;
                default:
                    HandleCommand(CommandLine.Parse(redirected ? [] : launchArgs), redirected);
                    return;
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Write("activation failed: " + exception.GetType().Name);
        }
    }

    void HandleCommand(CommandRequest request, bool redirected)
    {
        if (request.Files.Count > 0)
        {
            Log.Write($"command line: {request.Files.Count} files");
            if (request.Goal is Goal goal)
            {
                long? target = request.CustomMB is double mb ? TargetSizeChoice.Custom.Bytes(mb) : null;
                state.ReceiveExternal(request.Files, goal, target);
            }
            else
            {
                state.ReceiveExternal(request.Files);
            }
            return;
        }
        if (redirected && !request.Background && !state.IsPanelPresented)
        {
            state.HotKey();
            panel.ActivateSoon();
        }
    }

    public static async Task Restart()
    {
        if (Current is App app)
        {
            app.Shutdown();
            app.state.Cancel();
            await app.state.Flush();
        }
        var result = AppInstance.Restart("");
        Log.Write("restart: " + result);
        Environment.Exit(0);
    }

    void Shutdown()
    {
        settingsWindow?.CommitPending();
        Program.Instance?.UnregisterKey();
        LoupeWindow.CloseAll();
        tray.Dispose();
    }

    async Task Quit()
    {
        Log.Write("quit");
        Shutdown();
        state.Cancel();
        await state.Flush();
        settingsWindow?.Close();
        trayWindow?.Close();
        panel.Close();
        Exit();
    }
}
