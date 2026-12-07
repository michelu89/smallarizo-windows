using Smallarizo.Shell;
using Windows.ApplicationModel;

namespace Smallarizo.App;

public static class Autostart
{
    public const string TaskId = "SmallarizoStartup";

    static bool? packagedState;

    public static bool IsEnabled => ShellActions.IsPackaged ? packagedState ?? false : ShellActions.RunAtLogin;

    public static async Task Refresh()
    {
        if (!ShellActions.IsPackaged) return;
        try
        {
            var task = await StartupTask.GetAsync(TaskId);
            packagedState = task.State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            packagedState = false;
        }
    }

    public static async Task<string?> Set(bool enabled)
    {
        try
        {
            if (!ShellActions.IsPackaged)
            {
                ShellActions.RunAtLogin = enabled;
                return null;
            }
            var task = await StartupTask.GetAsync(TaskId);
            if (!enabled)
            {
                task.Disable();
                packagedState = false;
                return null;
            }
            var state = await task.RequestEnableAsync();
            packagedState = state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
            return state switch
            {
                StartupTaskState.DisabledByUser => L.T("Turned off in Windows Settings under Apps > Startup."),
                StartupTaskState.DisabledByPolicy => L.T("Your organisation does not allow this."),
                _ => null,
            };
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Write("autostart failed: " + exception.GetType().Name);
            return L.T("Could not be changed.");
        }
    }
}
