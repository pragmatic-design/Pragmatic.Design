using System.Text.Json.Serialization;

namespace Pragmatic.Persistence.Sql.Core.Tests.JsonKeys;

[JsonSerializable(typeof(Dictionary<string, string>))]
public sealed partial class LabelsJsonContext : JsonSerializerContext;
