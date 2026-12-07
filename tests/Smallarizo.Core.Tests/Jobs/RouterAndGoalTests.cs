using System.Text.Json;

namespace Smallarizo.Core.Tests;

public class RouterTests
{
    static ImageKind Kind(string raw) => ImageKindExtensions.All.First(k => k.ToString().Equals(raw, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void SharedRouterTableMatches()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "shared", "router-table.json")));
        var count = 0;
        foreach (var route in document.RootElement.GetProperty("routes").EnumerateArray())
        {
            var source = Kind(route.GetProperty("source").GetString()!);
            var goalRaw = route.GetProperty("goal").GetString()!;
            var goals = goalRaw == "*" ? GoalExtensions.All : [GoalExtensions.Parse(goalRaw)!.Value];
            foreach (var goal in goals)
            {
                var output = EngineRouter.OutputKind(source, goal, route.GetProperty("alpha").GetBoolean(), route.GetProperty("photo").GetBoolean());
                Assert.Equal(Kind(route.GetProperty("output").GetString()!), output);
                count++;
            }
        }
        Assert.True(count > 20);
    }

    [Fact]
    public void SharedGoalTableMatches()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "shared", "router-table.json")));
        foreach (var entry in document.RootElement.GetProperty("goals").EnumerateArray())
        {
            var goal = GoalExtensions.Parse(entry.GetProperty("goal").GetString())!.Value;
            var target = entry.GetProperty("targetBytes");
            Assert.Equal(target.ValueKind == JsonValueKind.Null ? null : target.GetInt32(), goal.TargetBytes());
            var edge = entry.GetProperty("maxLongEdge");
            Assert.Equal(edge.ValueKind == JsonValueKind.Null ? null : edge.GetInt32(), goal.MaxLongEdge());
            Assert.Equal(entry.GetProperty("toSRGB").GetBoolean(), goal.ConvertsToSrgb());
        }
        var thresholds = document.RootElement.GetProperty("thresholds");
        Assert.Equal(QualityLevels.InvisibleThreshold, thresholds.GetProperty("invisible").GetDouble());
        Assert.Equal(QualityLevels.SlightThreshold, thresholds.GetProperty("slight").GetDouble());
        Assert.Equal(thresholds.GetProperty("smallestMinimum").GetDouble(), Goal.Smallest.MinimumSsim());
    }

    [Theory]
    [MemberData(nameof(AllGoals))]
    public void JpegAlwaysStaysJpeg(Goal goal) =>
        Assert.Equal(ImageKind.Jpeg, EngineRouter.OutputKind(ImageKind.Jpeg, goal, false, true));

    [Theory]
    [MemberData(nameof(AllGoals))]
    public void HeicAlwaysBecomesJpegOnWindows(Goal goal) =>
        Assert.Equal(ImageKind.Jpeg, EngineRouter.OutputKind(ImageKind.Heic, goal, false, true));

    [Theory]
    [MemberData(nameof(AllGoals))]
    public void PngRouting(Goal goal)
    {
        Assert.Equal(ImageKind.Jpeg, EngineRouter.OutputKind(ImageKind.Png, goal, false, true));
        Assert.Equal(ImageKind.Png, EngineRouter.OutputKind(ImageKind.Png, goal, false, false));
        Assert.Equal(ImageKind.Png, EngineRouter.OutputKind(ImageKind.Png, goal, true, true));
        Assert.Equal(ImageKind.Png, EngineRouter.OutputKind(ImageKind.Png, goal, true, false));
    }

    [Fact]
    public void PreferencesRespectMailGoalsAndEncoders()
    {
        var traits = new ImageTraits(false, ContentClass.PhotoLike);
        Assert.Equal(ImageKind.Webp, EngineRouter.Plan(ImageKind.Png, Goal.Auto, traits, OutputPreference.Webp, _ => true).Kind);
        Assert.Equal(ImageKind.Jpeg, EngineRouter.Plan(ImageKind.Png, Goal.Email5MB, traits, OutputPreference.Webp, _ => true).Kind);
        Assert.Equal(ImageKind.Tiff, EngineRouter.Plan(ImageKind.Tiff, Goal.Auto, traits, OutputPreference.KeepOriginal, _ => true).Kind);
        var keepPng = EngineRouter.Plan(ImageKind.Png, Goal.Auto, traits, OutputPreference.KeepOriginal, _ => true);
        Assert.Equal(ImageKind.Png, keepPng.Kind);
        Assert.True(keepPng.Palettize);
        Assert.Equal(ImageKind.Jpeg, EngineRouter.Plan(ImageKind.Heic, Goal.Auto, traits, OutputPreference.KeepOriginal, k => k != ImageKind.Heic).Kind);
    }

    [Fact]
    public void RetinaScreenshotsAreHalvedOnlyForSharingGoals()
    {
        var traits = new ImageTraits(false, ContentClass.UiText, true, true);
        Assert.True(EngineRouter.Plan(ImageKind.Png, Goal.Smallest, traits).DownscaleRetina);
        Assert.True(EngineRouter.Plan(ImageKind.Png, Goal.Messenger, traits).DownscaleRetina);
        Assert.False(EngineRouter.Plan(ImageKind.Png, Goal.Auto, traits).DownscaleRetina);
        Assert.False(EngineRouter.Plan(ImageKind.Png, Goal.Smallest, traits with { IsRetina = false }).DownscaleRetina);
    }

    [Fact]
    public void RouterPicksAnEngineThatSupportsTheKind()
    {
        var router = new EngineRouter([new FakeEngine(new HashSet<ImageKind> { ImageKind.Png }), new FakeEngine(new HashSet<ImageKind> { ImageKind.Jpeg, ImageKind.Heic })]);
        Assert.True(router.Engine(ImageKind.Png)!.Supports(ImageKind.Png));
        Assert.True(router.Engine(ImageKind.Heic)!.Supports(ImageKind.Heic));
        Assert.Null(new EngineRouter([]).Engine(ImageKind.Jpeg));
    }

    public static TheoryData<Goal> AllGoals() => new(GoalExtensions.All);
}

public class PresetTests
{
    [Fact]
    public void GoalParameters()
    {
        Assert.Equal(5_000_000, Goal.Email5MB.TargetBytes());
        Assert.Equal(2_000_000, Goal.Portal2MB.TargetBytes());
        Assert.Null(Goal.Auto.TargetBytes());
        Assert.Equal(2560, Goal.Messenger.MaxLongEdge());
        Assert.False(Goal.Auto.ConvertsToSrgb());
        Assert.True(Goal.Messenger.ConvertsToSrgb());
        Assert.Equal(0.985, Goal.Auto.MinimumSsim());
        Assert.DoesNotContain(GoalExtensions.All, g => g.RawValue().Contains("whats", StringComparison.OrdinalIgnoreCase));
        foreach (var goal in GoalExtensions.All) Assert.Equal(goal, GoalExtensions.Parse(goal.RawValue()));
    }

    [Fact]
    public void BatchBudgetIsSplitProportionally()
    {
        var items = new[] { 1_000_000L, 3_000_000, 6_000_000 }
            .Select((bytes, index) => new IntakeItem($"C:\\tmp\\{index}.jpg", ImageKind.Jpeg, bytes, 100)).ToList();
        var jobs = Job.Batch(items, Goal.Email5MB);
        Assert.Equal(new long?[] { 500_000, 1_500_000, 3_000_000 }, jobs.Select(j => j.ByteBudget));
        Assert.True(jobs.Sum(j => j.ByteBudget!.Value) <= 5_000_000);
        Assert.All(Job.Batch(items, Goal.Auto), j => Assert.Null(j.ByteBudget));
        Assert.All(Job.Batch(items, Goal.CustomSize, 1_000_000), j => Assert.NotNull(j.ByteBudget));
    }
}
