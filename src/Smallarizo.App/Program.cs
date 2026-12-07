using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Smallarizo.Core;

namespace Smallarizo.App;

public static class Program
{
    public static AppInstance? Instance { get; private set; }

    [STAThread]
    static int Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        if (CommandLine.WantsHelp(args))
        {
            CommandLine.PrintHelp();
            return 0;
        }
        var instance = AppInstance.FindOrRegisterForKey("Smallarizo.Main");
        if (!instance.IsCurrent)
        {
            var absolute = CommandLine.Absolute(args, Environment.CurrentDirectory);
            if (!absolute.SequenceEqual(args) && Environment.ProcessPath is string self)
            {
                var start = new System.Diagnostics.ProcessStartInfo(self) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() };
                foreach (var arg in absolute) start.ArgumentList.Add(arg);
                System.Diagnostics.Process.Start(start)?.Dispose();
                return 0;
            }
            var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
            instance.RedirectActivationToAsync(activation).AsTask().Wait();
            return 0;
        }
        Instance = instance;
        Application.Start(parameters =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App(args);
        });
        return 0;
    }
}
