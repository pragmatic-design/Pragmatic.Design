namespace Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Models;

/// <summary>A reportable member of an entity, as the catalog writes its reads.</summary>
/// <param name="Name">The name a report query names it by.</param>
/// <param name="Kind">The <c>ReportFieldKind</c> member: Text, Integer, Decimal, Date, Boolean, Identifier or Enum.</param>
/// <param name="Read">The member read on a row named <c>row</c>, e.g. <c>row.Amount</c> or <c>row.Customer!.Country</c>.</param>
/// <param name="ValueType">The member's type without <c>Nullable</c>, fully qualified.</param>
/// <param name="IsNullableValue">Whether the member is a <c>Nullable</c> value type, so a date's parts are read through <c>.Value</c>.</param>
/// <param name="ReadPermission">The permission a caller needs to name the member in a query; null for none.</param>
internal sealed record ReportFieldModel(
    string Name,
    string Kind,
    string Read,
    string ValueType,
    bool IsNullableValue,
    string? ReadPermission);
