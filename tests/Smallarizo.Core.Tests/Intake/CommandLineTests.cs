namespace Smallarizo.Core.Tests;

public class CommandLineTests
{
    [Fact]
    public void RelativeFilesBecomeAbsoluteAgainstTheCallersFolder()
    {
        var absolute = CommandLine.Absolute(["--goal", "email", "a.jpg", @"sub\b.pdf", "--background"], @"C:\Work");

        Assert.Equal(["--goal", "email", @"C:\Work\a.jpg", @"C:\Work\sub\b.pdf", "--background"], absolute);
    }

    [Fact]
    public void AbsoluteArgumentsStayTheSame()
    {
        string[] args = ["--mb", "2", @"C:\x\a.jpg"];

        Assert.Equal(args, CommandLine.Absolute(args, @"D:\elsewhere"));
    }

    [Fact]
    public void AMegabyteLimitMeansACustomSize()
    {
        var request = CommandLine.Parse(["--goal", "email", "--mb", "1,5", @"C:\x\a.jpg"]);

        Assert.Equal(Goal.CustomSize, request.Goal);
        Assert.Equal(1.5, request.CustomMB);
        Assert.Equal([@"C:\x\a.jpg"], request.Files);
    }

    [Fact]
    public void GermanGoalNamesAreUnderstood()
    {
        Assert.Equal(Goal.Smallest, CommandLine.ParseGoal("winzig"));
        Assert.Equal(Goal.Portal2MB, CommandLine.ParseGoal("portal_2mb"));
    }

    [Fact]
    public void QuotedPartsStayTogether()
    {
        Assert.Equal(["app.exe", @"C:\My Files\a.jpg", "--background"], CommandLine.Split(@"app.exe ""C:\My Files\a.jpg"" --background"));
    }
}
