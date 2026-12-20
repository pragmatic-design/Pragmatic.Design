namespace Pragmatic.Persistence.ReportQueries.Engines;

/// <summary>A query between <see cref="ReportQueryRecord" /> and an engine's row or document.</summary>
internal static class ReportQueryFields
{
    /// <summary><paramref name="target" /> with <paramref name="record" />'s fields.</summary>
    public static T From<T>(T target, ReportQueryRecord record) where T : IReportQueryFields
    {
        target.Id = record.Id;
        target.TenantId = record.TenantId;
        target.Name = record.Name;
        target.Source = record.Source;
        target.Draft = record.Draft;
        target.Published = record.Published;
        target.PublishedColumns = record.PublishedColumns;
        target.PublishedAt = record.PublishedAt.UtcTicks;
        target.CreatedBy = record.CreatedBy;
        target.CreatedAt = record.CreatedAt.UtcTicks;
        target.UpdatedAt = record.UpdatedAt.UtcTicks;
        return target;
    }

    /// <summary>The record <paramref name="source" /> holds.</summary>
    public static ReportQueryRecord ToRecord(IReportQueryFields source) => new()
    {
        Id = source.Id,
        TenantId = source.TenantId,
        Name = source.Name,
        Source = source.Source,
        Draft = source.Draft,
        Published = source.Published,
        PublishedColumns = source.PublishedColumns,
        PublishedAt = new DateTimeOffset(source.PublishedAt, TimeSpan.Zero),
        CreatedBy = source.CreatedBy,
        CreatedAt = new DateTimeOffset(source.CreatedAt, TimeSpan.Zero),
        UpdatedAt = new DateTimeOffset(source.UpdatedAt, TimeSpan.Zero),
    };
}
