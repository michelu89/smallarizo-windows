using Microsoft.UI.Dispatching;

namespace Smallarizo.App;

public static class DispatcherTimers
{
    public static void RunAfter(this DispatcherQueue queue, TimeSpan delay, Action action)
    {
        var timer = queue.CreateTimer();
        timer.Interval = delay;
        timer.IsRepeating = false;
        timer.Tick += (_, _) => action();
        timer.Start();
    }

    public static DispatcherQueueTimer Repeating(this DispatcherQueue queue, TimeSpan interval, Action tick)
    {
        var timer = queue.CreateTimer();
        timer.Interval = interval;
        timer.Tick += (_, _) => tick();
        return timer;
    }
}
