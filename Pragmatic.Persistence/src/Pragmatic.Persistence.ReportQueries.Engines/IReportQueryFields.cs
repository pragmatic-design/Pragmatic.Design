namespace Pragmatic.Persistence.ReportQueries.Engines;

/// <summary>
///     The fields of <c>__ReportQueries</c> the Sql engine's row and the documents engine's document share, so one mapping serves both
///     (<see cref="ReportQueryFields" />). The instants are UTC ticks, as EF Core's configuration stores them.
/// </summary>
public interface IReportQueryFields
{
    Guid Id { get; set; }

    string TenantId { get; set; }

    string Name { get; set; }

    string Source { get; set; }

    string Draft { get; set; }

    string Published { get; set; }

    string PublishedColumns { get; set; }

    long PublishedAt { get; set; }

    string CreatedBy { get; set; }

    long CreatedAt { get; set; }

    long UpdatedAt { get; set; }
}
