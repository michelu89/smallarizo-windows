namespace Smallarizo.Core;

public sealed class DropHover
{
    public static readonly TimeSpan ExitDelay = TimeSpan.FromMilliseconds(90);

    public Goal? Current { get; private set; }

    public bool Enter(Goal goal)
    {
        var changed = Current != goal;
        Current = goal;
        return changed;
    }

    public bool ClearIfStill(Goal goal)
    {
        if (Current != goal) return false;
        Current = null;
        return true;
    }

    public void Reset() => Current = null;
}
