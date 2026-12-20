using System.Text.Json;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>A condition on a member: <c>{ "field": "Status", "operator": "eq", "value": "Shipped" }</c>.</summary>
public sealed record ReportFilter
{
    /// <summary>The member, by its catalog name.</summary>
    public string Field { get; init; } = "";

    /// <summary><c>eq</c>, <c>ne</c>, <c>gt</c>, <c>ge</c>, <c>lt</c>, <c>le</c>; <c>contains</c> and <c>startsWith</c> on text.</summary>
    public string Operator { get; init; } = "eq";

    /// <summary>The value compared with, as the member's type writes it in JSON (an enum by its name); null compares with no value.</summary>
    public JsonElement? Value { get; init; }
}
