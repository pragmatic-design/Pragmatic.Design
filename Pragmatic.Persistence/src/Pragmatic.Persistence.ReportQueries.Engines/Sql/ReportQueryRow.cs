using Pragmatic.Persistence.Sql.Attributes;

namespace Pragmatic.Persistence.ReportQueries.Engines.Sql;

/// <summary>
///     A query of an <c>[EnableReportQueries]</c> boundary the Sql engine serves (<c>__ReportQueries</c>), read and written by
///     <see cref="SqlReportQueryStore" />. The table is EF Core's (<c>ReportQueryRecordConfiguration</c>), column for column, so a database holds
///     one <c>__ReportQueries</c> whichever engine writes it.
/// </summary>
[Entity]
[Table("__ReportQueries")]
public sealed class ReportQueryRow : IReportQueryFields
{
    /// <summary>The longest tenant or user id, as EF Core's configuration bounds it.</summary>
    public const int MaxKeyLength = 128;

    [Key]
    public Guid Id { get; set; }

    [MaxLength(MaxKeyLength)]
    public string TenantId { get; set; } = "";

    [MaxLength(ReportQueryRecord.MaxNameLength)]
    public string Name { get; set; } = "";

    [MaxLength(ReportQueryRecord.MaxSourceLength)]
    public string Source { get; set; } = "";

    /// <summary>The definition being edited, as JSON; unbounded, as the configuration's column.</summary>
    public string Draft { get; set; } = "";

    /// <summary>The definition a run reads, as JSON; empty until the query is published.</summary>
    public string Published { get; set; } = "";

    /// <summary>The result's columns at publication, as JSON.</summary>
    public string PublishedColumns { get; set; } = "";

    /// <summary>When it was last published, in UTC ticks.</summary>
    public long PublishedAt { get; set; }

    [MaxLength(MaxKeyLength)]
    public string CreatedBy { get; set; } = "";

    /// <summary>When it was saved, in UTC ticks.</summary>
    public long CreatedAt { get; set; }

    /// <summary>When it last changed, in UTC ticks.</summary>
    public long UpdatedAt { get; set; }
}
