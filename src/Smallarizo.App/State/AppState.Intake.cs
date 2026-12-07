using Smallarizo.Core;

namespace Smallarizo.App;

public sealed partial class AppState
{
    public void ReceiveDrop(IReadOnlyList<string> paths, Goal goal)
    {
        DragFinished();
        DropAccepted();
        Log.Write($"drop: {paths.Count} items, goal {goal.RawValue()}");
        flow.Drop(paths, goal);
    }

    public async void ChooseFiles(Goal goal)
    {
        var paths = await FilePickers.ChooseFiles(OwnerWindow);
        flow.Run(paths, goal);
    }

    public async void ChooseFilesThenGoal()
    {
        var paths = await FilePickers.ChooseFiles(OwnerWindow);
        if (paths.Count > 0) AskForGoal(paths);
    }

    public async void ChooseFoldersThenGoal()
    {
        var paths = await FilePickers.ChooseFolders(OwnerWindow);
        if (paths.Count > 0) AskForGoal(paths);
    }

    public void AskForGoal(IReadOnlyList<string> paths) => flow.AskForGoal(paths);

    public void ReceiveExternal(IReadOnlyList<string> paths)
    {
        AskForGoal(ExistingPaths(paths));
    }

    public void ReceiveExternal(IReadOnlyList<string> paths, Goal goal, long? customTarget = null)
    {
        flow.Run(ExistingPaths(paths), goal, customTarget);
    }

    public void HandleScreenshots(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        Log.Write($"screenshots: {paths.Count}");
        flow.Screenshots(paths);
    }

    public void Choose(Goal goal) => flow.ChooseGoal(goal);

    public void CancelGoalChoice() => flow.CancelGoalChoice();

    public bool CanPaste => Phase is PanelPhase.DropZone or PanelPhase.Results or PanelPhase.AddingMore && !IsProcessing;

    public async void Paste()
    {
        if (!CanPaste) return;
        var paths = await ClipboardService.ReadAsync(Inbox);
        Log.Write($"paste: {paths.Count} items");
        if (paths.Count == 0)
        {
            ShowNotice(L.T("The clipboard contains no image and no file."));
            return;
        }
        Notice = null;
        AskForGoal(paths);
    }
}
