using System.Text.Json.Serialization;

namespace Pragmatic.Persistence.UserData;

/// <summary>The serializer of the framework's own kind, <see cref="GridLayout" />: written here, so it needs nothing from the application.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(GridLayout))]
internal sealed partial class UserDataJsonContext : JsonSerializerContext;
