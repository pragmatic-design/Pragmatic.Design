using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Pragmatic.Persistence.Sql.Functions;

/// <summary>
///     The statements of a <c>[HasDisplayName]</c> entity: the expression that composes a row's name in the database from the pattern that
///     applies to it, the <c>UPDATE</c> that writes it for a set of rows, and the triggers that write it again when a parent a token reads
///     changes (<see cref="Triggers" />). Nothing here reads a row into the application.
/// </summary>
/// <remarks>
///     <para>
///         The pattern is data, the tokens are not: the expression expands the pattern's parts (JSON, in order) and replaces each token with a
///         <c>CASE</c> over the tokens the map names, so the SQL is the same for every pattern and a pattern can only choose among them. A token
///         the map does not know reads as nothing.
///     </para>
///     <para>
///         Which pattern: per language, the tenant's for the row's category, else the tenant's with no category; with none in any language, the
///         attribute's pattern in <c>culture</c>; else the row's key in <c>culture</c>. A localized token is read in the pattern's language,
///         else in <c>culture</c>.
///     </para>
///     <para>Linked into Pragmatic.SourceGenerator as source, internal there: the generator writes these statements into the files it emits.</para>
/// </remarks>
#if PRAGMATIC_SOURCE_GENERATOR
internal
#else
public
#endif
    static partial class SqlDisplayName
{
    /// <summary>
    ///     How every statement names the row being named, and how a caller's predicate names its columns: the alias <c>e</c>, but on SQLite the
    ///     table itself, since an <c>UPDATE</c> inside a SQLite trigger takes no alias.
    /// </summary>
    public static string RowOf(SqlDialect dialect, SqlDisplayNameMap map) => dialect == SqlDialect.Sqlite ? Q(dialect, map.Table) : "e";

    /// <summary>
    ///     The name of the row <see cref="RowOf" /> as the JSON of a <c>LocalizedString</c>; never null. <paramref name="culture" /> is the
    ///     language of a name built without a tenant's pattern, and the fallback of a localized token.
    /// </summary>
    public static string Expression(SqlDialect dialect, SqlDisplayNameMap map, string culture)
    {
        var cultureLiteral = Literal(dialect, CheckCulture(culture));
        var language = $"dnp.{Q(dialect, map.PatternColumn("Language"))}";
        var parts = $"dnp.{Q(dialect, map.PatternColumn("Parts"))}";
        var chosen = $"{Scope(dialect, map, "dnp")} AND ({CategoryMatch(dialect, map, "dnp")} OR (dnp.{Q(dialect, map.PatternColumn("Category"))} IS NULL AND NOT EXISTS (SELECT 1 FROM {Q(dialect, map.PatternTable)} dnq WHERE {Scope(dialect, map, "dnq")} AND dnq.{Q(dialect, map.PatternColumn("Language"))} = {language} AND {CategoryMatch(dialect, map, "dnq")})))";

        string fromPatterns;
        if (dialect == SqlDialect.Sqlite)
        {
            // SQLite has no LATERAL; it takes a subquery as an aggregate's argument, which SQL Server refuses.
            fromPatterns = $"(SELECT {Empty(dialect, ObjectAggregate(dialect, language, PartsText(dialect, map, parts, language, cultureLiteral)))} FROM {Q(dialect, map.PatternTable)} dnp WHERE {chosen})";
        }
        else
        {
            var text = $"({PartsSelect(dialect, map, parts, language, cultureLiteral, Q(dialect, "Text"))})";
            var lateral = dialect is SqlDialect.SqlServer or SqlDialect.Oracle ? "CROSS APPLY" : "CROSS JOIN LATERAL";
            fromPatterns = $"(SELECT {Empty(dialect, ObjectAggregate(dialect, language, $"dnt.{Q(dialect, "Text")}"))} FROM {Q(dialect, map.PatternTable)} dnp {lateral} {text} dnt WHERE {chosen})";
        }

        var alternatives = new List<string> { fromPatterns };
        if (map.DefaultParts is { } defaultParts)
            alternatives.Add(SingleObject(dialect, cultureLiteral, PartsText(dialect, map, Literal(dialect, defaultParts), cultureLiteral, cultureLiteral)));
        alternatives.Add(SingleObject(dialect, cultureLiteral, AsText(dialect, $"{RowOf(dialect, map)}.{Q(dialect, map.Key)}")));
        return "COALESCE(" + string.Join(", ", alternatives) + ")";
    }

    /// <summary>The <c>UPDATE</c> that writes the name of the rows <paramref name="where" /> selects, a predicate over <see cref="RowOf" />'s columns.</summary>
    public static string Update(SqlDialect dialect, SqlDisplayNameMap map, string culture, string where)
    {
        var table = Q(dialect, map.Table);
        var set = $"{Q(dialect, map.Name)} = {Expression(dialect, map, culture)}";
        return dialect switch
        {
            SqlDialect.Sqlite => $"UPDATE {table} SET {set} WHERE {where}",
            SqlDialect.SqlServer => $"UPDATE e SET {set} FROM {table} AS e WHERE {where}",
            SqlDialect.Oracle => $"UPDATE {table} e SET e.{set} WHERE {where}",
            _ => $"UPDATE {table} AS e SET {set} WHERE {where}",
        };
    }

    /// <summary>
    ///     The keys of the next batch of a recompute, a statement: at most <paramref name="size" /> keys in order, of the rows of the tenant
    ///     <paramref name="tenant" /> (with a category, of that category), after the key <paramref name="after" /> (null for the first batch).
    ///     The three are the caller's parameters (<c>@p0</c>); a null tenant where the entity belongs to none.
    /// </summary>
    public static string BatchKeys(SqlDialect dialect, SqlDisplayNameMap map, string? tenant, string? category, string? after, string size)
    {
        var key = $"x.{Q(dialect, map.Key)}";
        var conditions = new List<string>();
        if (tenant is not null && map.Tenant is not null)
            conditions.Add($"x.{Q(dialect, map.Tenant)} = {tenant}");
        if (category is not null && map.Category is not null)
            conditions.Add($"LOWER({AsText(dialect, $"x.{Q(dialect, map.Category)}")}) = {category}");
        if (after is not null)
            conditions.Add($"{key} > {after}");
        var where = conditions.Count == 0 ? "" : " WHERE " + string.Join(" AND ", conditions);
        var from = $" FROM {Q(dialect, map.Table)} x{where} ORDER BY {key}";
        return dialect switch
        {
            SqlDialect.SqlServer => $"SELECT TOP ({size}) {key}{from}",
            SqlDialect.Oracle => $"SELECT {key}{from} FETCH FIRST {size} ROWS ONLY",
            _ => $"SELECT {key}{from} LIMIT {size}",
        };
    }

    /// <summary>The <c>UPDATE</c> of a batch: the rows whose keys <paramref name="batchKeys" /> (<see cref="BatchKeys" />) selects.</summary>
    public static string UpdateBatch(SqlDialect dialect, SqlDisplayNameMap map, string culture, string batchKeys)
        => Update(dialect, map, culture, $"{RowOf(dialect, map)}.{Q(dialect, map.Key)} IN ({SqlDialects.KeySubquery(dialect, batchKeys)})");

    /// <summary>
    ///     The last key of a batch, the next batch's start: a scalar named <c>Value</c> (what EF Core's raw scalar query reads), null when the
    ///     batch is empty. Read before the batch's update.
    /// </summary>
    /// <remarks>
    ///     The batch's keys in descending order, the first: not <c>MAX</c>, which PostgreSQL has no form of for a <c>uuid</c> and SQL Server
    ///     refuses on a <c>uniqueidentifier</c>. An ordering is what the next batch's <c>&gt;</c> compares by on every dialect, whatever the key.
    /// </remarks>
    public static string BatchEnd(SqlDialect dialect, SqlDisplayNameMap map, string batchKeys)
    {
        var key = $"k.{Q(dialect, map.Key)}";
        var from = $" FROM ({batchKeys}) k ORDER BY {key} DESC";
        return dialect switch
        {
            SqlDialect.SqlServer => $"SELECT TOP (1) {key} AS {Q(dialect, "Value")}{from}",
            SqlDialect.Oracle => $"SELECT {key} AS {Q(dialect, "Value")}{from} FETCH FIRST 1 ROWS ONLY",
            _ => $"SELECT {key} AS {Q(dialect, "Value")}{from} LIMIT 1",
        };
    }

    /// <summary>The name of the row whose key is <paramref name="key" /> (a parameter), as a column named <c>Value</c>.</summary>
    public static string Read(SqlDialect dialect, SqlDisplayNameMap map, string key)
        => $"SELECT x.{Q(dialect, map.Name)} AS {Q(dialect, "Value")} FROM {Q(dialect, map.Table)} x WHERE x.{Q(dialect, map.Key)} = {key}";

    /// <summary>The text of one language's name: the parts of <paramref name="partsJson" /> in order, each token replaced (a scalar subquery).</summary>
    private static string PartsText(SqlDialect dialect, SqlDisplayNameMap map, string partsJson, string language, string culture)
        => $"({PartsSelect(dialect, map, partsJson, language, culture, null)})";

    /// <summary>
    ///     The <c>SELECT</c> of the ordered concatenation of the parts <see cref="Expand" /> gives, named <paramref name="alias" /> when not null.
    ///     SQL Server aggregates no expression holding a subquery (a parent's column, a count): there each part's value is a column of a
    ///     <c>CROSS APPLY</c> first.
    /// </summary>
    private static string PartsSelect(SqlDialect dialect, SqlDisplayNameMap map, string partsJson, string language, string culture, string? alias)
    {
        var parts = Expand(dialect, partsJson);
        var value = $"CASE WHEN {parts.Token} IS NULL THEN {parts.Literal} ELSE COALESCE({TokenValue(dialect, map, parts.Token, language, culture)}, '') END";
        var name = alias is null ? "" : " AS " + alias;
        if (dialect != SqlDialect.SqlServer)
            return $"SELECT {StringAggregate(dialect, value, parts.Order)}{name} FROM {parts.From}";
        return $"SELECT {StringAggregate(dialect, "dnv.v", parts.Order)}{name} FROM {parts.From} CROSS APPLY (SELECT CAST({value} AS nvarchar(max)) AS v) dnv";
    }

    /// <summary>The value of the token named <paramref name="token" />: a <c>CASE</c> over the map's tokens, then the custom fields.</summary>
    private static string TokenValue(SqlDialect dialect, SqlDisplayNameMap map, string token, string language, string culture)
    {
        var text = new StringBuilder();
        if (map.Tokens.Count > 0)
        {
            text.Append("CASE ").Append(token);
            foreach (var known in map.Tokens)
                text.Append(" WHEN ").Append(Literal(dialect, known.Name)).Append(" THEN ").Append(Value(dialect, map, known, language, culture));
        }

        if (map.CustomFields is { } customFields)
        {
            const string prefix = "CustomFields.";
            var id = Substring(dialect, token, prefix.Length + 1);
            var read = JsonText(dialect, $"{RowOf(dialect, map)}.{Q(dialect, customFields)}", id);
            var field = $"CASE WHEN {token} LIKE {Literal(dialect, prefix + "%")} THEN {read} END";
            if (text.Length == 0)
                return field;
            text.Append(" ELSE ").Append(field);
        }

        return text.Length == 0 ? "NULL" : text.Append(" END").ToString();
    }

    /// <summary>A token's value as text: the record's column, its parent's (a subquery on the foreign key), or its children's count.</summary>
    private static string Value(SqlDialect dialect, SqlDisplayNameMap map, SqlDisplayNameToken token, string language, string culture)
    {
        if (token.Kind == SqlDisplayNameTokenKind.Count)
            return AsText(dialect, $"(SELECT COUNT(*) FROM {Q(dialect, token.Table!)} dnc WHERE dnc.{Q(dialect, token.ForeignKey!)} = {RowOf(dialect, map)}.{Q(dialect, map.Key)})");
        var owner = token.IsParent ? "dnr" : RowOf(dialect, map);
        var column = $"{owner}.{Q(dialect, token.Column)}";
        var value = token.Kind switch
        {
            SqlDisplayNameTokenKind.Localized => $"COALESCE({JsonText(dialect, column, language)}, {JsonText(dialect, column, culture)})",
            SqlDisplayNameTokenKind.Date => DateText(dialect, column),
            SqlDisplayNameTokenKind.Number => NumberText(dialect, column),
            SqlDisplayNameTokenKind.Guid => $"LOWER({AsText(dialect, column)})",
            _ => AsText(dialect, column),
        };
        return token.IsParent
            ? $"(SELECT {value} FROM {Q(dialect, token.Table!)} dnr WHERE dnr.{Q(dialect, token.Key!)} = {RowOf(dialect, map)}.{Q(dialect, token.ForeignKey!)})"
            : value;
    }

    /// <summary>The patterns of the entity type, of the row's tenant: <paramref name="alias" />'s rows a row may use.</summary>
    private static string Scope(SqlDialect dialect, SqlDisplayNameMap map, string alias)
    {
        var scope = $"{alias}.{Q(dialect, map.PatternColumn("EntityType"))} = {Literal(dialect, map.EntityType)}";
        if (!map.PatternsByTenant)
            return scope;
        var tenant = $"{alias}.{Q(dialect, map.PatternColumn("TenantId"))}";
        return map.Tenant is { } column
            ? $"{scope} AND {tenant} = {RowOf(dialect, map)}.{Q(dialect, column)}"
            : $"{scope} AND ({tenant} IS NULL OR {tenant} = '')"; // Oracle reads '' as NULL
    }

    /// <summary>True where <paramref name="alias" />'s pattern names the row's category; never without one.</summary>
    private static string CategoryMatch(SqlDialect dialect, SqlDisplayNameMap map, string alias)
        => map.Category is { } category
            ? $"{alias}.{Q(dialect, map.PatternColumn("Category"))} = LOWER({AsText(dialect, $"{RowOf(dialect, map)}.{Q(dialect, category)}")})"
            : "1 = 0";

    /// <summary>A culture as a literal: letters, digits and <c>-</c>, which nothing escapes.</summary>
    private static string CheckCulture(string culture)
    {
        if (culture.Length is 0 or > 35 || culture.Any(c => !(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-')))
            throw new ArgumentException($"'{culture}' is not a culture name", nameof(culture));
        return culture;
    }

    private static string Q(SqlDialect dialect, string identifier) => SqlDialects.Quote(dialect, identifier);
}
