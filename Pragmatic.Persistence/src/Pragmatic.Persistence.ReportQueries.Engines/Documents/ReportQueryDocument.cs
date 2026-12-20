using Pragmatic.Persistence.Documents.Attributes;
using Pragmatic.Persistence.Documents.Schema;

namespace Pragmatic.Persistence.ReportQueries.Engines.Documents;

/// <summary>
///     A query of an <c>[EnableReportQueries]</c> boundary the documents engine serves (collection <c>__ReportQueries</c>), read and written by
///     <see cref="DocReportQueryStore" />. The fields are <see cref="Sql.ReportQueryRow" />'s columns.
/// </summary>
[Document("__ReportQueries")]
public sealed partial class ReportQueryDocument : IReportQueryFields
{
    /// <summary>The collection in a boundary's <c>{Boundary}DocSchema</c>: the index EF Core's configuration declares, with its name.</summary>
    public static readonly DocCollectionSchema Schema = new("__ReportQueries", "/id",
    [
        new DocIndex("IX___ReportQueries_TenantId", ["TenantId"]),
    ], []);

    [Key]
    public Guid Id { get; set; }

    public string TenantId { get; set; } = "";

    public string Name { get; set; } = "";

    public string Source { get; set; } = "";

    /// <summary>The definition being edited, as JSON.</summary>
    public string Draft { get; set; } = "";

    /// <summary>The definition a run reads, as JSON; empty until the query is published.</summary>
    public string Published { get; set; } = "";

    /// <summary>The result's columns at publication, as JSON.</summary>
    public string PublishedColumns { get; set; } = "";

    /// <summary>When it was last published, in UTC ticks: a BSON datetime keeps milliseconds only.</summary>
    public long PublishedAt { get; set; }

    public string CreatedBy { get; set; } = "";

    /// <summary>When it was saved, in UTC ticks.</summary>
    public long CreatedAt { get; set; }

    /// <summary>When it last changed, in UTC ticks.</summary>
    public long UpdatedAt { get; set; }
}
