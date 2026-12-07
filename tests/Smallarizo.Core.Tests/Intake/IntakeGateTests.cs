namespace Smallarizo.Core.Tests;

public class IntakeGateTests
{
    [Theory]
    [InlineData(PanelPhase.ChoosingGoal, false, IntakeKind.Screenshots, IntakeAction.Queue)]
    [InlineData(PanelPhase.MergeSetup, false, IntakeKind.Screenshots, IntakeAction.Queue)]
    [InlineData(PanelPhase.Results, false, IntakeKind.Screenshots, IntakeAction.Start)]
    [InlineData(PanelPhase.Hidden, false, IntakeKind.Screenshots, IntakeAction.Start)]
    [InlineData(PanelPhase.ChoosingGoal, true, IntakeKind.Choose, IntakeAction.Replace)]
    [InlineData(PanelPhase.Results, false, IntakeKind.Choose, IntakeAction.Start)]
    [InlineData(PanelPhase.ChoosingGoal, true, IntakeKind.Drop, IntakeAction.Start)]
    public void NewFilesFollowOneRule(PanelPhase phase, bool hasPending, IntakeKind kind, IntakeAction expected)
    {
        Assert.Equal(expected, IntakeGate.Decide(phase, hasPending, kind));
    }
}
