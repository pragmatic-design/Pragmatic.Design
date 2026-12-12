using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;
using Pragmatic.Persistence.OptionSets;

namespace Pragmatic.Persistence.EFCore.Query;

/// <summary>
///     Translates <see cref="OptionLabels.Text" /> — one language of a label stored as a JSON object of culture → text — into the database's
///     JSON extraction, the languages tried in <see cref="OptionLabels.Cultures" />' order: what a sort or a filter on an option's label
///     compares (#1134).
/// </summary>
/// <remarks>
///     The culture is a constant of the query (<see cref="OptionLabels.InCulture{T, TResult}" />): Oracle's <c>JSON_VALUE</c> takes a literal
///     path only, and a constant keeps one statement per language. PostgreSQL reads the text column as <c>json</c>
///     (<c>json_extract_path_text</c>), SQL Server and Oracle through <c>JSON_VALUE</c>, SQLite through <c>json_extract</c>. Another provider
///     leaves the call untranslated, and EF Core refuses the query naming it.
/// </remarks>
internal sealed class OptionLabelTextTranslator(ISqlExpressionFactory sql, IRelationalTypeMappingSource mappings, string? provider) : IMethodCallTranslator
{
    private static readonly MethodInfo TextMethod = ((MethodCallExpression)((Expression<Func<string?>>)(() => OptionLabels.Text(null, ""))).Body).Method;

    public SqlExpression? Translate(SqlExpression? instance, MethodInfo method, IReadOnlyList<SqlExpression> arguments, IDiagnosticsLogger<DbLoggerCategory.Query> logger)
    {
        if (method != TextMethod)
            return null;
        if (arguments[1] is not SqlConstantExpression { Value: string culture })
            throw new InvalidOperationException(
                "OptionLabels.Text reads a language the query names as a constant: bind it with OptionLabels.InCulture, as a generated query does.");

        var text = mappings.FindMapping(typeof(string));
        SqlExpression? result = null;
        foreach (var candidate in OptionLabels.Cultures(culture).Reverse())
        {
            if (Extract(arguments[0], candidate, text) is not { } extracted)
                return null;
            result = result is null ? extracted : sql.Coalesce(extracted, result, text);
        }

        return result;
    }

    /// <summary>The member <paramref name="culture" /> of the JSON object in <paramref name="label" />, as text; null on a provider it has no form on.</summary>
    private SqlExpression? Extract(SqlExpression label, string culture, RelationalTypeMapping? text)
    {
        var name = provider ?? "";
        // The culture is a name's characters only (OptionLabels.Cultures refuses any other), so it is quoted in the path as it is.
        var path = sql.Constant($"$.\"{culture}\"", text);
        // Null whatever its arguments are: a language the object does not hold. Propagating the arguments' nullability instead, EF Core
        // reads a non-null column and a constant path as a non-null result and drops every COALESCE after the first language (measured).
        bool[] propagates = [false, false];
        if (name.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
        {
            var json = sql.Convert(label, typeof(string), mappings.FindMapping("json"));
            return sql.Function("json_extract_path_text", [json, sql.Constant(culture, text)], nullable: true, propagates, typeof(string), text);
        }

        if (name.Contains("SqlServer", StringComparison.OrdinalIgnoreCase) || name.Contains("Oracle", StringComparison.OrdinalIgnoreCase))
            return sql.Function("JSON_VALUE", [label, path], nullable: true, propagates, typeof(string), text);
        if (name.Contains("Sqlite", StringComparison.OrdinalIgnoreCase))
            return sql.Function("json_extract", [label, path], nullable: true, propagates, typeof(string), text);
        return null;
    }
}
