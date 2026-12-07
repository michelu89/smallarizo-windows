using System.Text.Json;

namespace Smallarizo.App;

public sealed class LicenseEntry
{
    public const string OwnLicense = "GPL-3.0";
    public const string OwnCopyright = "Copyright © 2026 michelu89";

    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string License { get; set; } = "";
    public List<string> Copyright { get; set; } = [];
    public List<LicenseSection> Sections { get; set; } = [];

    public static LicenseEntry? Own()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "License.txt");
        if (!File.Exists(path)) return null;
        return new LicenseEntry
        {
            Name = "Smallarizo",
            Version = App.Version,
            License = OwnLicense,
            Copyright = [OwnCopyright],
            Sections = [new LicenseSection { Kind = "license", Detail = OwnLicense, Text = File.ReadAllText(path) }],
        };
    }

    public static List<LicenseEntry> LoadAll()
    {
        var list = new List<LicenseEntry>();
        if (Own() is LicenseEntry own) list.Add(own);
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Assets", "ThirdPartyLicenses.json");
            if (File.Exists(path)) list.AddRange(JsonSerializer.Deserialize(File.ReadAllBytes(path), LicenseJson.Default.ListLicenseEntry) ?? []);
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Write("licenses unreadable: " + exception.GetType().Name);
        }
        return list;
    }
}
