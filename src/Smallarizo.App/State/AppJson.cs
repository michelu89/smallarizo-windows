using System.Text.Json.Serialization;

namespace Smallarizo.App;

[JsonSerializable(typeof(SettingsData))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
internal sealed partial class AppJson : JsonSerializerContext;
