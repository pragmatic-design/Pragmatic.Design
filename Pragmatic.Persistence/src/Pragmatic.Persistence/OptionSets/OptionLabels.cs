using Pragmatic.Internationalization.Types;

namespace Pragmatic.Persistence.OptionSets;

/// <summary>
///     What a generated projection writes to read the label of an option kept in a table (<see cref="TenantOptionsAttribute" />): a
///     subquery on the option table, in the query that reads the row, and the label in the caller's culture once it is read.
/// </summary>
/// <remarks>
///     A generated projection is a static expression and has no database to name the table with. It names it with <see cref="Table{TOption}" />
///     instead, and the engine that runs the query puts its own table there: EF Core's <c>OptionTableQueryInterceptor</c> puts the context's
///     query root. Without a database, in <c>FromEntity</c>, the label is not read at all.
/// </remarks>
public static class OptionLabels
{
    /// <summary>The option table, inside a query the engine runs: a stand-in the engine replaces, which cannot be read in memory.</summary>
    public static IQueryable<TOption> Table<TOption>()
        where TOption : class
        => OptionTable<TOption>.Instance;

    /// <summary>The label read from the table, in the culture of the caller; null when the row holds no option or the table no such key.</summary>
    public static string? Read(LocalizedString? label) => label?.Value;
}
