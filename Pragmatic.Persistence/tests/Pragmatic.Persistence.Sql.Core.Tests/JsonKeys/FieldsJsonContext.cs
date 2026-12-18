using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pragmatic.Persistence.Sql.Core.Tests.JsonKeys;

[JsonSerializable(typeof(Dictionary<string, JsonElement>))]
public sealed partial class FieldsJsonContext : JsonSerializerContext;
