using System.Linq.Expressions;
using System.Text.Json;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     A reportable member of <typeparamref name="TEntity" /> and the typed reads the generator wrote for it: the key part it groups by, the
///     aggregates over a group, the comparison a filter makes. A query composes them; nothing is looked up by name or built by reflection.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="Key" /> is typed to the slot of <see cref="Pragmatic.Persistence.Expressions.ReportKey" /> its kind fills:
///         <c>string?</c> for text, <c>long?</c> for integers and enums, <c>decimal?</c> for other numbers, <c>bool?</c>, <c>Guid?</c>. A date has
///         no key of its value: <see cref="Year" />, <see cref="Month" /> and <see cref="Day" /> are its buckets, as <c>long?</c>
///         (<c>yyyy</c>, <c>yyyymm</c>, <c>yyyymmdd</c>).
///     </para>
///     <para>
///         The aggregates take the group's rows and answer the value boxed: the boxing is the projection's last step, which every engine reads
///         past.
///     </para>
/// </remarks>
public sealed class ReportField<TEntity> : ReportField
{
    /// <summary>A member described by its name, kind and filter.</summary>
    public ReportField(string name, ReportFieldKind kind, Func<string, JsonElement?, ReportComparison<TEntity>> filter, string? readPermission = null)
        : base(name, kind, readPermission)
    {
        Ensure.Ensure.ThrowIfNull(filter);
        Filter = filter;
    }

    /// <summary>The comparison of the member with a value, by operator: what a <see cref="ReportFilter" /> becomes.</summary>
    public Func<string, JsonElement?, ReportComparison<TEntity>> Filter { get; }

    /// <summary>The key part, typed to its slot; null for a date.</summary>
    public LambdaExpression? Key { get; init; }

    /// <summary>A date's year (<c>yyyy</c>).</summary>
    public Expression<Func<TEntity, long?>>? Year { get; init; }

    /// <summary>A date's month (<c>yyyymm</c>).</summary>
    public Expression<Func<TEntity, long?>>? Month { get; init; }

    /// <summary>A date's day (<c>yyyymmdd</c>).</summary>
    public Expression<Func<TEntity, long?>>? Day { get; init; }

    /// <summary>The sum over a group's rows; null when the member does not sum.</summary>
    public Expression<Func<IEnumerable<TEntity>, object?>>? Sum { get; init; }

    /// <summary>The average over a group's rows; null when the member does not average.</summary>
    public Expression<Func<IEnumerable<TEntity>, object?>>? Average { get; init; }

    /// <summary>The smallest value of a group's rows; null when the member has no order.</summary>
    public Expression<Func<IEnumerable<TEntity>, object?>>? Min { get; init; }

    /// <summary>The largest value of a group's rows; null when the member has no order.</summary>
    public Expression<Func<IEnumerable<TEntity>, object?>>? Max { get; init; }
}
