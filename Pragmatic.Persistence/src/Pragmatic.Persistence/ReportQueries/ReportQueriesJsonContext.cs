using System.Text.Json.Serialization;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     The serializer of what <c>__ReportQueries</c> stores and a run answers: the definitions, the published columns, and the rows, whose values
///     are one of the types a column holds. Written here, so it needs nothing from the application.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ReportQueryDefinition))]
[JsonSerializable(typeof(List<ReportColumn>))]
[JsonSerializable(typeof(List<object?[]>))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(decimal))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(Guid))]
[JsonSerializable(typeof(DateTime))]
[JsonSerializable(typeof(DateTimeOffset))]
[JsonSerializable(typeof(DateOnly))]
internal sealed partial class ReportQueriesJsonContext : JsonSerializerContext;
