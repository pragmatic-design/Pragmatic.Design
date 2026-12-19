using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Pragmatic.Persistence.UserData;

namespace Pragmatic.Persistence.EFCore.UserData;

/// <summary>
///     EF Core's mapping of <c>__UserData</c>, applied by the generated context of an <see cref="EnableUserDataAttribute" /> boundary. The
///     migration schema (<c>SchemaMetadataTransform</c>) and the engines' rows describe the same table, column for column.
/// </summary>
public sealed class UserDataRecordConfiguration : IEntityTypeConfiguration<UserDataRecord>
{
    /// <summary>The table's name.</summary>
    public const string TableName = "__UserData";

    /// <summary>The index a list reads: a user's documents of a kind for a target, in a tenant.</summary>
    public const string ListIndex = "IX___UserData_TenantId_Kind_Target_OwnerId";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<UserDataRecord> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable(TableName);
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        builder.Property(r => r.TenantId).IsRequired().HasMaxLength(UserDataRecord.MaxKeyLength);
        builder.Property(r => r.OwnerId).IsRequired().HasMaxLength(UserDataRecord.MaxKeyLength);
        builder.Property(r => r.Kind).IsRequired().HasMaxLength(UserDataRecord.MaxKeyLength);
        builder.Property(r => r.Target).IsRequired().HasMaxLength(UserDataRecord.MaxKeyLength);
        builder.Property(r => r.Name).IsRequired().HasMaxLength(UserDataRecord.MaxNameLength);
        builder.Property(r => r.SharedWithRole).IsRequired().HasMaxLength(UserDataRecord.MaxKeyLength);
        builder.Property(r => r.IsDefault);
        builder.Property(r => r.SharedWithTenant);
        // Unbounded: each provider's large string, as the outbox's payload.
        builder.Property(r => r.Payload).IsRequired();

        // UTC ticks, as the engines store them: one integer every provider and engine orders alike.
        builder.Property(r => r.CreatedAt).HasConversion(Ticks);
        builder.Property(r => r.UpdatedAt).HasConversion(Ticks);
        builder.Ignore(r => r.IsShared);

        builder.HasIndex(r => new { r.TenantId, r.Kind, r.Target, r.OwnerId }).HasDatabaseName(ListIndex);
    }

    private static readonly ValueConverter<DateTimeOffset, long> Ticks = new(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
}
