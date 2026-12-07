using System.Text.Json.Serialization;

namespace Smallarizo.Storage;

[JsonSerializable(typeof(List<HistoryEntry>))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = false)]
internal sealed partial class StorageJson : JsonSerializerContext;
