using System.Collections.Immutable;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Transforms;

/// <summary>The report queries of an <c>[EnableReportQueries]</c> boundary (#1145), in its database.</summary>
/// <remarks>
///     Mirrors <c>Pragmatic.Persistence.EFCore</c>'s <c>ReportQueryRecordConfiguration</c>: the boundary's context maps the table, and the schema
///     an application creates comes from here.
/// </remarks>
internal static partial class SchemaMetadataTransform
{
    /// <summary>The longest key column (tenant, creator): <c>ReportQueryRecordConfiguration.MaxKeyLength</c>.</summary>
    private const int ReportQueryKeyLength = 128;

    /// <summary>A query's name: <c>ReportQueryRecord.MaxNameLength</c>.</summary>
    private const int ReportQueryNameLength = 200;

    /// <summary>The entity a query reads: <c>ReportQueryRecord.MaxSourceLength</c>.</summary>
    private const int ReportQuerySourceLength = 128;

    /// <summary>One report query: its tenant, its draft, and what was published of it.</summary>
    private static TableSchemaModel BuildReportQueriesTable(EfCoreProvider provider)
    {
        var schemaName = provider switch
        {
            EfCoreProvider.PostgreSql => "public",
            EfCoreProvider.SqlServer => "dbo",
            _ => null
        };

        string Str(int len) => SqlTypeMapper.MapToSqlType("System.String", provider, len, null, null, false);
        var text = SqlTypeMapper.MapToSqlType("System.String", provider);
        var ticks = SqlTypeMapper.MapToSqlType("System.Int64", provider);

        var columns = ImmutableArray.Create(
            new ColumnSchemaModel("Id", SqlTypeMapper.MapToSqlType("System.Guid", provider), false, true),
            new ColumnSchemaModel("TenantId", Str(ReportQueryKeyLength), false, false),
            new ColumnSchemaModel("Name", Str(ReportQueryNameLength), false, false),
            new ColumnSchemaModel("Source", Str(ReportQuerySourceLength), false, false),
            new ColumnSchemaModel("Draft", text, false, false),
            new ColumnSchemaModel("Published", text, false, false),
            new ColumnSchemaModel("PublishedColumns", text, false, false),
            new ColumnSchemaModel("PublishedAt", ticks, false, false),
            new ColumnSchemaModel("CreatedBy", Str(ReportQueryKeyLength), false, false),
            new ColumnSchemaModel("CreatedAt", ticks, false, false),
            new ColumnSchemaModel("UpdatedAt", ticks, false, false));

        var indexes = ImmutableArray.Create(new IndexSchemaModel("IX___ReportQueries_TenantId", ImmutableArray.Create("TenantId")));

        return new TableSchemaModel("__ReportQueries", schemaName, null, columns, indexes, ImmutableArray<ForeignKeySchemaModel>.Empty);
    }
}
