using Microsoft.EntityFrameworkCore;
using Pragmatic.Persistence.EFCore.Converters;
using Pragmatic.Persistence.EFCore.CustomFields;

namespace Pragmatic.Persistence.EFCore.Tests.Integration.CustomFields;

/// <summary>
///     The custom field column as the generated context maps it, and the reads <see cref="CustomFieldDbFunctions" /> registers for the provider:
///     <c>jsonb</c> on PostgreSQL, <c>nvarchar(max)</c> on SQL Server, <c>TEXT</c> on SQLite.
/// </summary>
public sealed class FieldedContext(DbContextOptions<FieldedContext> options, FieldedProvider provider) : DbContext(options)
{
    public DbSet<FieldedItem> Items => Set<FieldedItem>();

    public FieldedProvider Provider { get; } = provider;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FieldedItem>(e =>
        {
            e.ToTable("FieldedItems");
            e.HasKey(x => x.Id);
            e.Property(x => x.Fields)
                .HasConversion(new CustomFieldValuesConverter(), new CustomFieldValuesComparer())
                .IsRequired()
                .HasColumnType(Provider switch
                {
                    FieldedProvider.PostgreSql => "jsonb",
                    FieldedProvider.SqlServer => "nvarchar(max)",
                    _ => "TEXT",
                });
        });

        modelBuilder.HasCustomFieldFunctions(Database.ProviderName);
    }
}
