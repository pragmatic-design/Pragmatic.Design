using System.Collections.Immutable;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Transforms;

/// <summary>The history of the <c>[Audited]</c> entities' members (#1137), emitted beside the trail's tables.</summary>
/// <remarks>
///     Mirrors <c>Pragmatic.Audit.EFCore</c>'s <c>AuditFieldChangeEntityTypeConfiguration</c>, the dual source the trail's other tables live with:
///     without it the interceptor stages a row for a table no migration created, and the save fails. <c>AuditSchemaMatchesEfModelTests</c> holds the
///     two in step.
/// </remarks>
internal static partial class SchemaMetadataTransform
{
    /// <summary>Each member change: the entry's hash it belongs to, who and when, the member, and its values unless left out or redacted.</summary>
    private static TableSchemaModel BuildAuditFieldChangesTable(EfCoreProvider provider)
    {
        var schemaName = provider switch
        {
            EfCoreProvider.PostgreSql => "public",
            EfCoreProvider.SqlServer => "dbo",
            _ => null
        };

        string Str(int len) => SqlTypeMapper.MapToSqlType("System.String", provider, len, null, null, false);
        var ticks = SqlTypeMapper.MapToSqlType("System.Int64", provider);
        var text = SqlTypeMapper.MapToSqlType("System.String", provider);

        var columns = ImmutableArray.Create(
            new ColumnSchemaModel("Id", SqlTypeMapper.MapToSqlType("System.Guid", provider), false, true),
            new ColumnSchemaModel("ValueHash", SqlTypeMapper.MapToSqlType("System.Byte[]", provider, 32), false, false),
            new ColumnSchemaModel("OccurredAt", ticks, false, false),
            new ColumnSchemaModel("TenantId", Str(128), true, false),
            new ColumnSchemaModel("TargetType", Str(256), false, false),
            new ColumnSchemaModel("TargetId", Str(128), false, false),
            new ColumnSchemaModel("Operation", Str(128), false, false),
            new ColumnSchemaModel("ActorRef", Str(128), true, false),
            new ColumnSchemaModel("OnBehalfOfRef", Str(128), true, false),
            new ColumnSchemaModel("Member", Str(128), false, false),
            new ColumnSchemaModel("Recorded", SqlTypeMapper.MapToSqlType("System.Int32", provider), false, false),
            new ColumnSchemaModel("PersonalData", SqlTypeMapper.MapToSqlType("System.Boolean", provider), false, false),
            new ColumnSchemaModel("OldValue", text, true, false),
            new ColumnSchemaModel("NewValue", text, true, false));

        var indexes = ImmutableArray.Create(
            new IndexSchemaModel("IX___AuditFieldChanges_TargetType_TargetId_OccurredAt", ImmutableArray.Create("TargetType", "TargetId", "OccurredAt")));

        return new TableSchemaModel("__AuditFieldChanges", schemaName, null, columns, indexes,
            ImmutableArray<ForeignKeySchemaModel>.Empty);
    }
}
