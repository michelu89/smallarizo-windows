namespace Smallarizo.Core.Tests;

public class PanelMachineTests
{
    static PanelMachine Machine(params PanelEvent[] events)
    {
        var m = new PanelMachine();
        foreach (var e in events) m.Handle(e);
        return m;
    }

    static readonly PanelEvent DragBegan = PanelEventKind.DragBegan;
    static readonly PanelEvent DragBeganWithResults = PanelEventKind.DragBeganWithResults;
    static readonly PanelEvent DragEnded = PanelEventKind.DragEndedWithoutDrop;
    static readonly PanelEvent Dropped = PanelEventKind.Dropped;
    static readonly PanelEvent Idle = PanelEventKind.IdleTimeout;
    static readonly PanelEvent Results = PanelEvent.JobsFinished(true);
    static readonly PanelEvent Empty = PanelEvent.JobsFinished(false);

    [Fact]
    public void DragWithoutDropRestoresThePreviousState()
    {
        Assert.Equal(PanelPhase.DropZone, Machine(DragBegan).Phase);
        Assert.Equal(PanelPhase.Hidden, Machine(DragBegan, DragEnded).Phase);
        Assert.Equal(PanelPhase.Results, Machine(Dropped, Results, DragBegan, DragEnded).Phase);
        Assert.Equal(PanelPhase.Results, Machine(Dropped, Results, PanelEvent.MailPressed(true), DragBegan, DragEnded).Phase);
    }

    [Fact]
    public void DropFlowNeverGetsStuck()
    {
        Assert.Equal(PanelPhase.Working, Machine(DragBegan, Dropped).Phase);
        Assert.Equal(PanelPhase.Results, Machine(DragBegan, Dropped, Results).Phase);
        Assert.Equal(PanelPhase.DropZone, Machine(DragBegan, Dropped, Empty).Phase);
        Assert.Equal(PanelPhase.Hidden, Machine(DragBegan, DragBegan, DragEnded).Phase);
        var m = Machine(Dropped, DragBegan, DragEnded);
        Assert.Equal(PanelPhase.Working, m.Phase);
        m.Handle(Results);
        Assert.Equal(PanelPhase.Results, m.Phase);
        Assert.Equal(PanelPhase.Results, Machine(Dropped, DragBegan, Results, DragEnded).Phase);
    }

    [Fact]
    public void AddingMoreKeepsTheCards()
    {
        var m = Machine(Dropped, Results);
        m.Handle(DragBeganWithResults);
        Assert.Equal(PanelPhase.AddingMore, m.Phase);
        m.Handle(DragEnded);
        Assert.Equal(PanelPhase.Results, m.Phase);
        Assert.Equal(PanelPhase.Working, Machine(Dropped, Results, DragBeganWithResults, Dropped).Phase);
        Assert.Equal(PanelPhase.Results, Machine(Dropped, Results, DragBeganWithResults, Dropped, Results).Phase);
        Assert.Equal(PanelPhase.AddingMore, Machine(Dropped, Results, Idle, DragBeganWithResults).Phase);
        Assert.Equal(PanelPhase.Hidden, Machine(Dropped, Results, Idle, DragBeganWithResults, DragEnded).Phase);
        Assert.Equal(PanelPhase.AddingMore, Machine(Dropped, Results, DragBeganWithResults, Idle).Phase);
        Assert.Equal(PanelPhase.Results, Machine(Dropped, DragBeganWithResults, Results, DragEnded).Phase);
    }

    [Fact]
    public void ChosenFilesWaitForAGoal()
    {
        Assert.Equal(PanelPhase.ChoosingGoal, Machine(PanelEventKind.FilesChosen).Phase);
        Assert.Equal(PanelPhase.Working, Machine(PanelEventKind.FilesChosen, PanelEventKind.GoalChosen).Phase);
        Assert.Equal(PanelPhase.Hidden, Machine(PanelEventKind.FilesChosen, PanelEventKind.GoalCancelled).Phase);
    }

    [Fact]
    public void CancellingAGoalReturnsToWhatWasShownBefore()
    {
        Assert.Equal(PanelPhase.Working, Machine(Dropped, PanelEventKind.FilesChosen, PanelEventKind.GoalCancelled).Phase);
        Assert.Equal(PanelPhase.Results, Machine(Dropped, Results, PanelEventKind.FilesChosen, PanelEventKind.GoalCancelled).Phase);
        Assert.Equal(PanelPhase.Results, Machine(Dropped, PanelEventKind.FilesChosen, Results, PanelEventKind.GoalCancelled).Phase);
        Assert.Equal(PanelPhase.Hidden, Machine(Dropped, PanelEventKind.FilesChosen, Empty, PanelEventKind.GoalCancelled).Phase);
        Assert.Equal(PanelPhase.Results, Machine(Dropped, Results, PanelEventKind.FilesChosen, DragBegan, DragEnded, PanelEventKind.GoalCancelled).Phase);
    }

    [Fact]
    public void MailOfferAndCompletion()
    {
        var m = Machine(Dropped, Results);
        m.Handle(PanelEvent.MailPressed(false));
        Assert.Equal(PanelPhase.Results, m.Phase);
        m.Handle(PanelEvent.MailPressed(true));
        Assert.Equal(PanelPhase.MailOffer, m.Phase);
        m.Handle(PanelEventKind.MailOfferDismissed);
        Assert.Equal(PanelPhase.Results, m.Phase);
        m.Handle(PanelEventKind.MailCompleted);
        Assert.Equal(PanelPhase.Hidden, m.Phase);
        Assert.Equal(PanelPhase.Working, Machine(Dropped, Results, PanelEvent.MailPressed(true), PanelEventKind.GoalChosen).Phase);
        Assert.Equal(PanelPhase.Hidden, Machine(Dropped, Results, PanelEvent.MailPressed(true), Idle).Phase);
    }

    [Fact]
    public void HidingRules()
    {
        foreach (var e in new[] { PanelEventKind.ClosePressed, PanelEventKind.ShareCompleted, PanelEventKind.DragOutSucceeded, PanelEventKind.AllItemsRemoved, PanelEventKind.MailCompleted })
        {
            Assert.Equal(PanelPhase.Hidden, Machine(Dropped, Results, e).Phase);
        }
        Assert.Equal(PanelPhase.Working, Machine(Dropped, Idle).Phase);
        Assert.Equal(PanelPhase.DropZone, Machine(DragBegan, Idle).Phase);
        Assert.Equal(PanelPhase.Hidden, Machine(Dropped, Results, Idle).Phase);
        Assert.Equal(PanelPhase.Hidden, Machine(Dropped, PanelEventKind.ClosePressed, Results).Phase);
    }

    [Fact]
    public void HotKeyTogglesAndTrayShowsResults()
    {
        Assert.Equal(PanelPhase.DropZone, Machine(PanelEvent.HotKey(false)).Phase);
        Assert.Equal(PanelPhase.Results, Machine(PanelEvent.HotKey(true)).Phase);
        Assert.Equal(PanelPhase.Hidden, Machine(PanelEvent.HotKey(true), PanelEvent.HotKey(true)).Phase);
        Assert.Equal(PanelPhase.Results, Machine(PanelEventKind.ShowResults).Phase);
        Assert.Equal(PanelPhase.Working, Machine(Dropped, PanelEventKind.ShowResults).Phase);
    }

    [Fact]
    public void MergeSetup()
    {
        var m = Machine(Dropped, Results);
        Assert.Equal(PanelPhase.MergeSetup, m.Handle(PanelEventKind.MergeRequested));
        Assert.Equal(PanelPhase.Results, m.Handle(PanelEventKind.MergeCancelled));
        m.Handle(PanelEventKind.MergeRequested);
        Assert.Equal(PanelPhase.Working, m.Handle(PanelEventKind.GoalChosen));
        Assert.Equal(PanelPhase.Results, m.Handle(Results));
        m.Handle(PanelEventKind.MergeRequested);
        Assert.Equal(PanelPhase.MergeSetup, m.Handle(Idle));
        m.Handle(DragBeganWithResults);
        Assert.Equal(PanelPhase.MergeSetup, m.Handle(DragEnded));
        var fresh = new PanelMachine();
        Assert.Equal(PanelPhase.Hidden, fresh.Handle(PanelEventKind.MergeRequested));
        fresh.Handle(Dropped);
        Assert.Equal(PanelPhase.Working, fresh.Handle(PanelEventKind.MergeRequested));
        Assert.Equal(PanelPhase.Working, fresh.Handle(PanelEventKind.MergeCancelled));
    }

    [Fact]
    public void DropHoverSwitchesTileToTile()
    {
        var hover = new DropHover();
        var first = hover.Enter(Goal.Auto);
        var second = hover.Enter(Goal.CustomSize);
        var cleared = hover.ClearIfStill(Goal.Auto);
        Assert.True(first && second && !cleared);
        Assert.Equal(Goal.CustomSize, hover.Current);
        var again = hover.Enter(Goal.CustomSize);
        Assert.False(again);
        Assert.True(hover.ClearIfStill(Goal.CustomSize));
        Assert.Null(hover.Current);
        hover.Enter(Goal.Smallest);
        hover.Reset();
        Assert.Null(hover.Current);
    }
}

public class PanelPlacementTests
{
    static readonly Rect Area = new(0, 0, 1920, 1040);

    [Fact]
    public void HandlesHugTheChosenEdgeInsideTheWorkArea()
    {
        var right = PanelPlacement.HandleFrame(PanelPosition.Right, Area);
        Assert.Equal(new Rect(1910, 488, 10, 64), right);
        var left = PanelPlacement.HandleFrame(PanelPosition.Left, Area);
        Assert.Equal(0, left.X);
        var topRight = PanelPlacement.HandleFrame(PanelPosition.TopRight, Area);
        Assert.Equal(28, topRight.Y);
        var bottomLeft = PanelPlacement.HandleFrame(PanelPosition.BottomLeft, Area);
        Assert.Equal(1040 - 28 - 64, bottomLeft.Y);
        var bottom = PanelPlacement.HandleFrame(PanelPosition.Bottom, Area);
        Assert.Equal(new Rect(928, 1030, 64, 10), bottom);
        var top = PanelPlacement.HandleFrame(PanelPosition.Top, Area);
        Assert.Equal(0, top.Y);
        foreach (var position in PanelPositions.All)
        {
            var frame = PanelPlacement.HandleFrame(position, Area, 1.5);
            Assert.True(frame.Left >= Area.Left && frame.Right <= Area.Right && frame.Top >= Area.Top && frame.Bottom <= Area.Bottom);
            var catchFrame = PanelPlacement.CatchFrame(position, Area, 1, false);
            Assert.Equal(2, position.HandleIsVertical() ? catchFrame.Width : catchFrame.Height);
        }
    }

    [Fact]
    public void ContentNeverLeavesTheWorkArea()
    {
        var taskbarTop = new Rect(0, 48, 1920, 1032);
        foreach (var position in PanelPositions.All)
        {
            var frame = PanelPlacement.ContentFrame(320, 2000, position, taskbarTop);
            Assert.True(frame.Top >= taskbarTop.Top && frame.Bottom <= taskbarTop.Bottom);
            Assert.True(frame.Left >= 0 && frame.Right <= 1920);
        }
        Assert.Equal(1600, PanelPlacement.ContentFrame(320, 400, PanelPosition.Right, Area).X);
        Assert.Equal(0, PanelPlacement.ContentFrame(320, 400, PanelPosition.BottomLeft, Area).X);
        Assert.Equal(640, PanelPlacement.ContentFrame(320, 400, PanelPosition.BottomLeft, Area).Y);
    }

    [Fact]
    public void CornersSlideSidewaysTopAndBottomVertically()
    {
        Assert.Equal(SlideEdge.Right, PanelPosition.TopRight.SlideEdge());
        Assert.Equal(SlideEdge.Left, PanelPosition.BottomLeft.SlideEdge());
        Assert.Equal(SlideEdge.Top, PanelPosition.Top.SlideEdge());
        Assert.Equal(SlideEdge.Bottom, PanelPosition.Bottom.SlideEdge());
        var shown = PanelPlacement.ContentFrame(300, 300, PanelPosition.Right, Area);
        Assert.Equal(1920, PanelPlacement.HiddenFrame(shown, PanelPosition.Right, Area).X);
        var top = PanelPlacement.ContentFrame(300, 300, PanelPosition.Top, Area);
        Assert.Equal(-300, PanelPlacement.HiddenFrame(top, PanelPosition.Top, Area).Y);
    }

    [Fact]
    public void ScreenFollowsTheMouseOrStaysOnTheMainScreen()
    {
        var screens = new List<Rect> { new(0, 0, 1920, 1080), new(1920, 0, 2560, 1440) };
        Assert.Equal(1, PanelPlacement.ScreenIndex(PanelScreenMode.FollowMouse, 2000, 100, screens));
        Assert.Equal(0, PanelPlacement.ScreenIndex(PanelScreenMode.Main, 2000, 100, screens));
        Assert.Equal(0, PanelPlacement.ScreenIndex(PanelScreenMode.FollowMouse, -500, 100, screens));
        Assert.Null(PanelPlacement.ScreenIndex(PanelScreenMode.FollowMouse, 0, 0, []));
        foreach (var p in PanelPositions.All) Assert.Equal(p, PanelPositions.Parse(p.RawValue()));
    }
}
