using System.Collections.Immutable;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Transforms;

/// <summary>The users' profile data of an <c>[EnableUserData]</c> boundary (#1144), in its database.</summary>
/// <remarks>
///     Mirrors <c>Pragmatic.Persistence.EFCore</c>'s <c>UserDataRecordConfiguration</c>: the boundary's context maps the table, and the schema an
///     application creates comes from here. <c>UserDataSchemaMatchesEfModelTests</c> holds the two in step.
/// </remarks>
internal static partial class SchemaMetadataTransform
{
    /// <summary>The longest key column (tenant, owner, kind, target, role): <c>UserDataRecord.MaxKeyLength</c>.</summary>
    private const int UserDataKeyLength = 128;

    /// <summary>A document's name: <c>UserDataRecord.MaxNameLength</c>.</summary>
    private const int UserDataNameLength = 200;

    /// <summary>One saved document: whose, of what kind, for which target, shared with whom, and its payload.</summary>
    private static TableSchemaModel BuildUserDataTable(EfCoreProvider provider)
    {
        var schemaName = provider switch
        {
            EfCoreProvider.PostgreSql => "public",
            EfCoreProvider.SqlServer => "dbo",
            _ => null
        };

        string Str(int len) => SqlTypeMapper.MapToSqlType("System.String", provider, len, null, null, false);
        var ticks = SqlTypeMapper.MapToSqlType("System.Int64", provider);
        var boolean = SqlTypeMapper.MapToSqlType("System.Boolean", provider);

        var columns = ImmutableArray.Create(
            new ColumnSchemaModel("Id", SqlTypeMapper.MapToSqlType("System.Guid", provider), false, true),
            new ColumnSchemaModel("TenantId", Str(UserDataKeyLength), false, false),
            new ColumnSchemaModel("OwnerId", Str(UserDataKeyLength), false, false),
            new ColumnSchemaModel("Kind", Str(UserDataKeyLength), false, false),
            new ColumnSchemaModel("Target", Str(UserDataKeyLength), false, false),
            new ColumnSchemaModel("Name", Str(UserDataNameLength), false, false),
            new ColumnSchemaModel("IsDefault", boolean, false, false),
            new ColumnSchemaModel("SharedWithRole", Str(UserDataKeyLength), false, false),
            new ColumnSchemaModel("SharedWithTenant", boolean, false, false),
            new ColumnSchemaModel("Payload", SqlTypeMapper.MapToSqlType("System.String", provider), false, false),
            new ColumnSchemaModel("CreatedAt", ticks, false, false),
            new ColumnSchemaModel("UpdatedAt", ticks, false, false));

        var indexes = ImmutableArray.Create(
            new IndexSchemaModel("IX___UserData_TenantId_Kind_Target_OwnerId", ImmutableArray.Create("TenantId", "Kind", "Target", "OwnerId")));

        return new TableSchemaModel("__UserData", schemaName, null, columns, indexes, ImmutableArray<ForeignKeySchemaModel>.Empty);
    }
}
