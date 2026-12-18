using System.Text.RegularExpressions;

namespace Pragmatic.Persistence.EFCore.DisplayNames;

/// <summary>The bridge from the display name statements (<c>DisplayNameStatements</c>) to EF Core's raw SQL.</summary>
public static partial class EfDisplayNameSql
{
    /// <summary>
    ///     <paramref name="sql" /> as <c>ExecuteSqlRaw</c> and <c>SqlQueryRaw</c> take it: <c>@p0</c>, <c>@p1</c>… become <c>{0}</c>,
    ///     <c>{1}</c>…, and every other brace is doubled, since EF Core formats the text with its parameters.
    /// </summary>
    /// <remarks>No literal of the statements spells <c>@p</c>: a pattern's JSON escapes the <c>@</c> and the braces.</remarks>
    public static string Raw(string sql)
    {
        Ensure.Ensure.ThrowIfNull(sql);
        return Parameter().Replace(sql.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal), "{$1}");
    }

    /// <summary>
    ///     The dialect name the statements are keyed by for an EF Core provider (<c>DatabaseFacade.ProviderName</c>); null for a provider that runs
    ///     no SQL (InMemory) or one the statements are not written for.
    /// </summary>
    public static string? DialectOf(string? providerName) => providerName switch
    {
        null => null,
        _ when providerName.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) => "PostgreSql",
        _ when providerName.Contains("SqlServer", StringComparison.OrdinalIgnoreCase) => "SqlServer",
        _ when providerName.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) => "Sqlite",
        _ when providerName.Contains("MySql", StringComparison.OrdinalIgnoreCase) => "MySql",
        _ when providerName.Contains("Oracle", StringComparison.OrdinalIgnoreCase) => "Oracle",
        _ => null,
    };

    [GeneratedRegex(@"@p(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex Parameter();
}
