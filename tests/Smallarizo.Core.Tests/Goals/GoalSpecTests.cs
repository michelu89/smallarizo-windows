namespace Smallarizo.Core.Tests;

public class GoalSpecTests
{
    [Theory]
    [InlineData(Goal.Auto, null)]
    [InlineData(Goal.Messenger, null)]
    [InlineData(Goal.Email5MB, 5_000_000L)]
    [InlineData(Goal.Portal2MB, 2_000_000L)]
    [InlineData(Goal.Smallest, null)]
    public void FixedGoalsIgnoreTheCustomTargetSize(Goal goal, long? expected)
    {
        Assert.Equal(expected, GoalSpec.For(goal, 750_000).TargetBytes);
    }

    [Fact]
    public void FitToSizeUsesTheCustomTargetSize()
    {
        var spec = GoalSpec.For(Goal.CustomSize, 750_000);
        Assert.Equal(750_000, spec.TargetBytes);
        Assert.True(spec.HasTargetSize);
        Assert.True(GoalSpec.For(Goal.CustomSize).HasTargetSize);
    }

    [Fact]
    public void OnlySizeGoalsHaveATargetSize()
    {
        Assert.Equal([Goal.Email5MB, Goal.Portal2MB, Goal.CustomSize], GoalExtensions.All.Where(g => GoalSpec.For(g).HasTargetSize));
    }

    [Fact]
    public void PdfSettingsGetSmallerTowardsTiny()
    {
        var auto = GoalSpec.For(Goal.Auto);
        var tiny = GoalSpec.For(Goal.Smallest);
        Assert.Equal((150.0, 0.75), (auto.PdfDpi, auto.PdfQuality));
        Assert.True(tiny.PdfDpi < auto.PdfDpi && tiny.PdfQuality < auto.PdfQuality);
    }

    [Fact]
    public void MailLimitIsTheEmailTargetSize()
    {
        Assert.Equal(GoalSpec.For(Goal.Email5MB).TargetBytes, MailSizePolicy.Limit);
    }
}
