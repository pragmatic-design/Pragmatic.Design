using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Pragmatic.Persistence.ReportQueries;

namespace Pragmatic.Persistence.EFCore.ReportQueries;

/// <summary>
///     EF Core's mapping of <c>__ReportQueries</c>, applied by the generated context of an <see cref="EnableReportQueriesAttribute" /> boundary.
///     The migration schema (<c>SchemaMetadataTransform</c>) and the engines' rows describe the same table, column for column.
/// </summary>
public sealed class ReportQueryRecordConfiguration : IEntityTypeConfiguration<ReportQueryRecord>
{
    /// <summary>The table's name.</summary>
    public const string TableName = "__ReportQueries";

    /// <summary>The index a list reads: a tenant's queries.</summary>
    public const string ListIndex = "IX___ReportQueries_TenantId";

    /// <summary>The longest tenant id.</summary>
    public const int MaxKeyLength = 128;

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ReportQueryRecord> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable(TableName);
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        builder.Property(r => r.TenantId).IsRequired().HasMaxLength(MaxKeyLength);
        builder.Property(r => r.Name).IsRequired().HasMaxLength(ReportQueryRecord.MaxNameLength);
        builder.Property(r => r.Source).IsRequired().HasMaxLength(ReportQueryRecord.MaxSourceLength);
        builder.Property(r => r.CreatedBy).IsRequired().HasMaxLength(MaxKeyLength);
        // Unbounded: each provider's large string, as the outbox's payload.
        builder.Property(r => r.Draft).IsRequired();
        builder.Property(r => r.Published).IsRequired();
        builder.Property(r => r.PublishedColumns).IsRequired();

        // UTC ticks, as the engines store them: one integer every provider and engine orders alike.
        builder.Property(r => r.PublishedAt).HasConversion(Ticks);
        builder.Property(r => r.CreatedAt).HasConversion(Ticks);
        builder.Property(r => r.UpdatedAt).HasConversion(Ticks);
        builder.Ignore(r => r.IsPublished);

        builder.HasIndex(r => r.TenantId).HasDatabaseName(ListIndex);
    }

    private static readonly ValueConverter<DateTimeOffset, long> Ticks = new(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
}
