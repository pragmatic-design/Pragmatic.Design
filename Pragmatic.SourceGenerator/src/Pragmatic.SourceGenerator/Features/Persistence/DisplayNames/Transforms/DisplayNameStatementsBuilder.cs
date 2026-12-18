using System.Collections.Generic;
using System.Linq;
using Pragmatic.Persistence.Sql;
using Pragmatic.Persistence.Sql.Functions;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Transforms;

/// <summary>
///     Writes a <c>[HasDisplayName]</c> entity's statements for every dialect, with <c>SqlDisplayName</c> itself (linked here as source): the
///     module does not know which database the host gives it, so it carries all five, and the registry picks the host's at run time.
/// </summary>
/// <remarks>
///     The culture is <see cref="CultureMarker" />, replaced at run time by the host's default culture. Parameters are written <c>@p0</c>, each
///     once: the row's key in the recompute and the read, the previous batch's last key in the next batch.
/// </remarks>
internal static class DisplayNameStatementsBuilder
{
    /// <summary>The runtime's <c>DisplayNameStatements.CultureMarker</c>.</summary>
    public const string CultureMarker = "x-pragmatic-culture";

    /// <summary>How many rows one batch of a recompute writes.</summary>
    public const string BatchSize = "500";

    private static readonly SqlDialect[] Dialects = [SqlDialect.Sqlite, SqlDialect.PostgreSql, SqlDialect.SqlServer, SqlDialect.MySql, SqlDialect.Oracle];

    public static EquatableArray<DisplayNameDialectModel> For(DisplayNameEntityModel entity, bool patternsByTenant, bool snakeCase)
    {
        var map = Map(entity, patternsByTenant, snakeCase);
        var models = new List<DisplayNameDialectModel>();
        foreach (var dialect in Dialects)
        {
            var key = $"{SqlDisplayName.RowOf(dialect, map)}.{SqlDialects.Quote(dialect, map.Key)}";
            var firstKeys = SqlDisplayName.BatchKeys(dialect, map, null, null, null, BatchSize);
            var nextKeys = SqlDisplayName.BatchKeys(dialect, map, null, null, "@p0", BatchSize);
            models.Add(new DisplayNameDialectModel(
                dialect.ToString(),
                SqlDisplayName.Update(dialect, map, CultureMarker, $"{key} = @p0"),
                SqlDisplayName.Read(dialect, map, "@p0"),
                SqlDisplayName.BatchEnd(dialect, map, firstKeys),
                SqlDisplayName.UpdateBatch(dialect, map, CultureMarker, firstKeys),
                SqlDisplayName.BatchEnd(dialect, map, nextKeys),
                SqlDisplayName.UpdateBatch(dialect, map, CultureMarker, nextKeys),
                SqlDisplayName.Triggers(dialect, map, CultureMarker).ToEquatableArray(),
                SqlDisplayName.DropTriggers(dialect, map).ToEquatableArray()));
        }

        return models.ToEquatableArray();
    }

    private static SqlDisplayNameMap Map(DisplayNameEntityModel entity, bool patternsByTenant, bool snakeCase)
    {
        string Name(DisplayNameColumn? column) => column?.For(snakeCase)!;
        var tokens = entity.Tokens
            .Select(t => new SqlDisplayNameToken(t.Name, (SqlDisplayNameTokenKind)System.Enum.Parse(typeof(SqlDisplayNameTokenKind), t.Kind), Name(t.Column),
                t.Table?.For(snakeCase), t.Key?.For(snakeCase), t.ForeignKey?.For(snakeCase)))
            .ToList();
        var patternTable = snakeCase ? Pragmatic.Contracts.SnakeCaseNames.Of(entity.PatternTable.TableName) : entity.PatternTable.TableName;
        return new SqlDisplayNameMap(entity.EntityType, Name(entity.Table), Name(entity.Key), Name(entity.Name), patternTable, tokens,
            entity.Tenant?.For(snakeCase), patternsByTenant, entity.Category?.For(snakeCase), entity.CustomFields?.For(snakeCase), entity.DefaultParts,
            snakeCase ? Pragmatic.Contracts.SnakeCaseNames.Of : null);
    }
}
