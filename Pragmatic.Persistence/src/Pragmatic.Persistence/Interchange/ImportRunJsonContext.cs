using System.Text.Json.Serialization;

namespace Pragmatic.Persistence.Interchange;

/// <summary>The serializer an import job writes its run with, as the progress its job reports, and the status route reads it back with.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(ImportRun))]
internal sealed partial class ImportRunJsonContext : JsonSerializerContext;
