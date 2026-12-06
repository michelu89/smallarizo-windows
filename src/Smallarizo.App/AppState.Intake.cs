using Smallarizo.Core;

namespace Smallarizo.App;

public sealed partial class AppState
{
    public void ReceiveDrop(IReadOnlyList<string> paths, Goal goal)
    {
        DragFinished();
        DropAccepted();
        Log.Write($"drop: {paths.Count} items, goal {goal.RawValue()}");
        Send(PanelEventKind.Dropped);
        Start(paths, goal);
    }

    public async void ChooseFiles(Goal goal)
    {
        var paths = await FilePickers.ChooseFiles(OwnerWindow);
        if (paths.Count == 0) return;
        Send(PanelEventKind.GoalChosen);
        Start(paths, goal);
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

    public void AskForGoal(IReadOnlyList<string> paths)
    {
        PendingPaths = paths.ToList();
        Send(PanelEventKind.FilesChosen);
    }

    public void ReceiveExternal(IReadOnlyList<string> paths)
    {
        var files = ExistingPaths(paths);
        if (files.Count > 0) AskForGoal(files);
    }

    public void ReceiveExternal(IReadOnlyList<string> paths, Goal goal, long? customTarget = null)
    {
        var files = ExistingPaths(paths);
        if (files.Count == 0) return;
        Send(PanelEventKind.GoalChosen);
        Start(files, goal, customTarget);
    }

    public void HandleScreenshots(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        Log.Write($"screenshots: {paths.Count}");
        screenshotBatch = true;
        Send(PanelEventKind.Dropped);
        Start(paths, Goal.Auto);
    }

    public void Choose(Goal goal)
    {
        var paths = PendingPaths;
        if (paths.Count == 0) return;
        Send(PanelEventKind.GoalChosen);
        Start(paths, goal);
    }

    public void CancelGoalChoice()
    {
        PendingPaths = [];
        Send(PanelEventKind.GoalCancelled);
    }

    public bool CanPaste => Phase is PanelPhase.DropZone or PanelPhase.Results or PanelPhase.AddingMore && !IsProcessing;

    public async void Paste()
    {
        if (!CanPaste) return;
        var paths = await ClipboardService.ReadAsync(NewInboxFolder());
        Log.Write($"paste: {paths.Count} items");
        if (paths.Count == 0)
        {
            ShowNotice(L.T("The clipboard contains no image and no file."));
            return;
        }
        Notice = null;
        PastedSources.UnionWith(paths);
        AskForGoal(paths);
    }
}
