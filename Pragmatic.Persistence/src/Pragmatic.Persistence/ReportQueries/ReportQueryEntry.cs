using System.Text.Json;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>A report query, as the routes of an <see cref="EnableReportQueriesAttribute" /> boundary answer it.</summary>
public sealed record ReportQueryEntry
{
    /// <summary>The query's id.</summary>
    public required Guid Id { get; init; }

    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>The entity the draft reads.</summary>
    public required string Source { get; init; }

    /// <summary>The draft, as <see cref="ReportQueryDefinition" /> JSON.</summary>
    public required JsonElement Draft { get; init; }

    /// <summary>The published definition; null while the query was never published.</summary>
    public JsonElement? Published { get; init; }

    /// <summary>The published result's columns; empty while the query was never published.</summary>
    public IReadOnlyList<ReportColumn> Columns { get; init; } = [];

    /// <summary>When it was last published; null while it was never published.</summary>
    public DateTimeOffset? PublishedAt { get; init; }

    /// <summary>When the draft last changed.</summary>
    public DateTimeOffset UpdatedAt { get; init; }
}
