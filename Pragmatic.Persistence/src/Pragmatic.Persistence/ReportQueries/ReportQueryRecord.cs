namespace Pragmatic.Persistence.ReportQueries;

/// <summary>A report query as <c>__ReportQueries</c> holds it on every store: its draft, and what was published of it.</summary>
/// <remarks>
///     ⚠️ "No value" is the empty string, never null, in <see cref="TenantId" />, <see cref="Published" /> and <see cref="PublishedColumns" />:
///     every engine compares a column with a parameter, and a null on either side compares as unknown on some of them.
/// </remarks>
public sealed class ReportQueryRecord
{
    /// <summary>The longest name a query may have.</summary>
    public const int MaxNameLength = 200;

    /// <summary>The longest source name.</summary>
    public const int MaxSourceLength = 128;

    /// <summary>The query's id.</summary>
    public Guid Id { get; set; }

    /// <summary>The tenant it belongs to; empty without one.</summary>
    public string TenantId { get; set; } = "";

    /// <summary>Its name.</summary>
    public string Name { get; set; } = "";

    /// <summary>The entity the draft reads.</summary>
    public string Source { get; set; } = "";

    /// <summary>The draft, as <see cref="ReportQueryDefinition" /> JSON.</summary>
    public string Draft { get; set; } = "";

    /// <summary>The published definition, as JSON; empty while the query was never published.</summary>
    public string Published { get; set; } = "";

    /// <summary>The published result's columns, as JSON: fixed at publication; empty while the query was never published.</summary>
    public string PublishedColumns { get; set; } = "";

    /// <summary>When it was last published; meaningful only when <see cref="Published" /> is not empty.</summary>
    public DateTimeOffset PublishedAt { get; set; }

    /// <summary>Who saved it first.</summary>
    public string CreatedBy { get; set; } = "";

    /// <summary>When it was saved first.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the draft last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Whether it was ever published.</summary>
    public bool IsPublished => Published.Length > 0;
}
