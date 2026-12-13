using System.Collections.Immutable;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Transforms;

internal static partial class SchemaMetadataTransform
{
    private const string UnboundedString = "nvarchar(max)";

    /// <summary>EF Core's type for a SQL Server string a key or an index holds, when no length is declared.</summary>
    private const string IndexableString = "nvarchar(450)";

    /// <summary>
    ///     <paramref name="table" /> with every unbounded string a key or an index holds as <c>nvarchar(450)</c>: SQL Server indexes no
    ///     <c>nvarchar(max)</c> (a key is at most 900 bytes), so the index would fail to create and the migration with it. EF Core's model
    ///     gives those columns the same type by convention, so the schema describes what the context maps.
    /// </summary>
    private static TableSchemaModel WithIndexableStrings(TableSchemaModel table)
    {
        var keyed = new HashSet<string>(table.Indexes.SelectMany(i => i.Columns), StringComparer.Ordinal);
        foreach (var column in table.Columns.Where(c => c.IsPrimaryKey))
            keyed.Add(column.Name);
        if (!table.Columns.Any(c => c.SqlType == UnboundedString && keyed.Contains(c.Name)))
            return table;

        var columns = table.Columns.Select(c => c.SqlType == UnboundedString && keyed.Contains(c.Name) ? c with { SqlType = IndexableString } : c);
        return table with { Columns = columns.ToImmutableArray() };
    }

    /// <summary>The live rows' filter as the other providers read it, and as T-SQL does: T-SQL has no boolean literal, a bit is 0.</summary>
    private const string LiveRows = "\"IsDeleted\" = false";

    private const string LiveRowsInTSql = "\"IsDeleted\" = 0";

    /// <summary>The same filter under the snake_case naming convention, which renamed its column before this pass reads it.</summary>
    private const string SnakeCaseLiveRows = "\"is_deleted\" = false";

    private const string SnakeCaseLiveRowsInTSql = "\"is_deleted\" = 0";

    /// <summary>
    ///     <paramref name="table" /> with every index filtered on the live rows written in T-SQL: with <c>false</c> the index fails to create on
    ///     SQL Server, and the migration with it, as the soft-delete column's <c>false</c> default did.
    /// </summary>
    private static TableSchemaModel WithTSqlFilters(TableSchemaModel table)
    {
        if (!table.Indexes.Any(i => InTSql(i.Filter) is not null))
            return table;

        var indexes = table.Indexes.Select(i => InTSql(i.Filter) is { } filter ? i with { Filter = filter } : i);
        return table with { Indexes = indexes.ToImmutableArray() };
    }

    /// <summary>The live rows' filter in T-SQL, under either convention; null for any other filter.</summary>
    private static string? InTSql(string? filter)
        => filter switch { LiveRows => LiveRowsInTSql, SnakeCaseLiveRows => SnakeCaseLiveRowsInTSql, _ => null };
}
