using System.Text.Json.Serialization;

namespace Smallarizo.Storage.Tests;

public sealed class SampleSettings
{
    public string Name { get; set; } = "default";
    public long Savings { get; set; }
}

[JsonSerializable(typeof(SampleSettings))]
internal sealed partial class SampleJson : JsonSerializerContext;

public sealed class SettingsFileTests : IDisposable
{
    readonly string folder = Path.Combine(Path.GetTempPath(), "SmzSettingsFile", Guid.NewGuid().ToString());

    SettingsFile<SampleSettings> Open() => new(Path.Combine(folder, "s.json"), SampleJson.Default.SampleSettings);

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }

    [Fact]
    public void ValuesSurviveAReload()
    {
        Open().Set("Name", d => d.Name = "x");

        Assert.Equal("x", Open().Data.Name);
    }

    [Fact]
    public void AnUnreadableFileGivesDefaults()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "s.json"), "{ not json");

        Assert.Equal("default", Open().Data.Name);
    }

    [Fact]
    public void AnUpdateWritesOnceAndNamesEveryChange()
    {
        var file = Open();
        var changed = new List<string>();
        file.Changed += changed.Add;

        file.Update(() =>
        {
            file.Set("Name", d => d.Name = "y");
            file.Set("Savings", d => d.Savings = 5);
            file.Set("Name", d => d.Name = "z");
        });

        Assert.Equal(1, file.Writes);
        Assert.Equal(["Name", "Savings"], changed);
        Assert.Equal("z", Open().Data.Name);
    }
}
