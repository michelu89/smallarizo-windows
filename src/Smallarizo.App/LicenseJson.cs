using System.Text.Json.Serialization;

namespace Smallarizo.App;

[JsonSerializable(typeof(List<LicenseEntry>))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal sealed partial class LicenseJson : JsonSerializerContext;
