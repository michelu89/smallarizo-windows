namespace Smallarizo.Core.Tests;

public class GoalOptionsTests
{
    [Fact]
    public void AFolderOfSvgsOnlyOffersAutomatic()
    {
        var folder = Path.Combine(Path.GetTempPath(), "SmzGoalOptions", Guid.NewGuid().ToString());
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        File.WriteAllText(Path.Combine(folder, "a.svg"), "<svg/>");
        File.WriteAllText(Path.Combine(folder, "sub", "b.SVG"), "<svg/>");

        Assert.True(GoalOptions.OnlyAutomatic([folder]));
        Directory.Delete(folder, true);
    }

    [Fact]
    public void MixedDropsKeepTheChosenGoal()
    {
        Assert.False(GoalOptions.OnlyAutomatic([@"C:\x\a.svg", @"C:\x\b.jpg"]));
        Assert.False(GoalOptions.OnlyAutomatic([]));
    }

    static IntakeResult Resolved(params (string Path, ImageKind Kind, long Bytes)[] items)
    {
        var result = new IntakeResult();
        foreach (var (path, kind, bytes) in items) result.Items.Add(new IntakeItem(path, kind, bytes, 100));
        return result;
    }

    [Fact]
    public void PlanSkipsFilesAlreadyInTheSessionWhateverTheSpelling()
    {
        var plan = IntakePlanner.Plan(Resolved(("C:/x/A.jpg", ImageKind.Jpeg, 10), ("C:/x/b.jpg", ImageKind.Jpeg, 20)), Goal.Auto, null, 0,
            OutputPreference.Automatic, ["c:/X/a.JPG"]);

        Assert.Equal(["C:/x/b.jpg"], plan.Jobs.Select(j => j.SourcePath));
        Assert.Equal(["C:/x/A.jpg"], plan.Duplicates);
        Assert.Equal(20, plan.NeededBytes);
    }

    [Fact]
    public void PlanTurnsAnSvgOnlyDropIntoAutomatic()
    {
        var plan = IntakePlanner.Plan(Resolved(("C:/x/a.svg", ImageKind.Svg, 10)), Goal.Smallest, null, 0, OutputPreference.Automatic, []);

        Assert.Equal(Goal.Auto, plan.Goal);
        Assert.Equal(Goal.Auto, plan.Jobs.Single().Goal);
    }

    [Fact]
    public void PlanSplitsTheTargetAcrossFreshFilesOnly()
    {
        var plan = IntakePlanner.Plan(Resolved(("C:/x/a.jpg", ImageKind.Jpeg, 300), ("C:/x/b.jpg", ImageKind.Jpeg, 100)), Goal.CustomSize, 1000, 0,
            OutputPreference.Automatic, ["C:/x/a.jpg"]);

        Assert.Equal(1000, plan.Jobs.Single().ByteBudget);
        Assert.Equal(1000, plan.Target);
    }
}
