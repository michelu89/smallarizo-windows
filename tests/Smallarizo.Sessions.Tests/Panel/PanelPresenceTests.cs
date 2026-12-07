namespace Smallarizo.Sessions.Tests;

public sealed class PanelPresenceTests
{
    static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void TheTimeoutFiresOnceAfterIdleTicks()
    {
        var presence = new PanelPresence();
        presence.ResultShown(3 * Second, pinned: false);
        Assert.False(presence.Tick(Second, inUse: false));
        Assert.False(presence.Tick(Second, inUse: false));
        Assert.True(presence.Tick(Second, inUse: false));
        Assert.False(presence.Tick(Second, inUse: false));
        Assert.False(presence.IsCounting);
    }

    [Fact]
    public void UsingThePanelStartsTheCountAgain()
    {
        var presence = new PanelPresence();
        presence.ResultShown(2 * Second, pinned: false);
        Assert.False(presence.Tick(Second, inUse: false));
        Assert.False(presence.Tick(Second, inUse: true));
        Assert.False(presence.Tick(Second, inUse: false));
        Assert.True(presence.Tick(Second, inUse: false));
    }

    [Fact]
    public void APinnedPanelNeverTimesOut()
    {
        var presence = new PanelPresence();
        presence.ResultShown(Second, pinned: true);
        Assert.False(presence.IsCounting);
        Assert.False(presence.Tick(10 * Second, inUse: false));
    }

    [Fact]
    public void ADragStopsTheCountAndOnlyTheFirstEnterStartsASession()
    {
        var presence = new PanelPresence();
        presence.ResultShown(Second, pinned: false);
        Assert.True(presence.DragEntered(4));
        Assert.False(presence.DragEntered(5));
        Assert.False(presence.IsCounting);
        Assert.Equal(4, presence.DragReleased());
        Assert.Null(presence.DragReleased());
    }

    [Fact]
    public void AnEndedDragReleasesNothing()
    {
        var presence = new PanelPresence();
        presence.DragEntered(1);
        presence.DragEnded();
        Assert.Null(presence.DragReleased());
        Assert.True(presence.DragEntered(2));
    }

    [Fact]
    public void ADragWithoutANewDropIsNoticed()
    {
        Assert.True(PanelPresence.EndedWithoutDrop(3, 3));
        Assert.False(PanelPresence.EndedWithoutDrop(3, 4));
    }
}
