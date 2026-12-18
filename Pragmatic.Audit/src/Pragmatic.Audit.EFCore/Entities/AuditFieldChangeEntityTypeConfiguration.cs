using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Pragmatic.Audit.EFCore.Entities;

/// <summary>
///     EF Core configuration for <see cref="AuditFieldChange" />. Table: <c>__AuditFieldChanges</c>, beside the trail and outside its chain.
/// </summary>
public sealed class AuditFieldChangeEntityTypeConfiguration : IEntityTypeConfiguration<AuditFieldChange>
{
    /// <summary>Default table name.</summary>
    public const string TableName = "__AuditFieldChanges";

    public void Configure(EntityTypeBuilder<AuditFieldChange> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.ValueHash).HasMaxLength(32).IsRequired();
        builder.Property(e => e.OccurredAt).HasConversion<UtcTicksConverter>().IsRequired();
        builder.Property(e => e.TenantId).HasMaxLength(128);
        builder.Property(e => e.TargetType).HasMaxLength(256).IsRequired();
        builder.Property(e => e.TargetId).HasMaxLength(128).IsRequired();
        builder.Property(e => e.Operation).HasMaxLength(128).IsRequired();
        builder.Property(e => e.ActorRef).HasMaxLength(128);
        builder.Property(e => e.OnBehalfOfRef).HasMaxLength(128);
        builder.Property(e => e.Member).HasMaxLength(128).IsRequired();
        builder.Property(e => e.Recorded).IsRequired();
        builder.Property(e => e.PersonalData).IsRequired();
        builder.Property(e => e.OldValue);
        builder.Property(e => e.NewValue);

        // A record's history, newest first, is the read this table exists for; an erasure finds a record's changes by the same columns.
        builder.HasIndex(e => new { e.TargetType, e.TargetId, e.OccurredAt });
    }
}
