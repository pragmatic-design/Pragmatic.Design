using System.Collections;
using System.Linq.Expressions;

namespace Pragmatic.Persistence.OptionSets;

/// <summary>
///     An option table inside a query, before the engine has put its own there: a query provider evaluates the call that returns it and keeps
///     its <see cref="Expression" /> (EF Core does so with a context's <c>Set&lt;T&gt;()</c>). It cannot be read.
/// </summary>
/// <typeparam name="TOption">The option table's row type.</typeparam>
public sealed class OptionTable<TOption> : IQueryable<TOption>
    where TOption : class
{
    private OptionTable() { }

    /// <summary>The one stand-in for <typeparamref name="TOption" />.</summary>
    public static OptionTable<TOption> Instance { get; } = new();

    /// <inheritdoc />
    public Type ElementType => typeof(TOption);

    /// <inheritdoc />
    public Expression Expression { get; } = new OptionTableExpression(typeof(TOption), typeof(IQueryable<TOption>));

    /// <inheritdoc />
    public IQueryProvider Provider => throw Unread();

    /// <inheritdoc />
    public IEnumerator<TOption> GetEnumerator() => throw Unread();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static InvalidOperationException Unread()
        => new($"The option table {typeof(TOption).Name} is read inside a query the engine runs, which puts its own table here; it cannot be read in memory.");
}
