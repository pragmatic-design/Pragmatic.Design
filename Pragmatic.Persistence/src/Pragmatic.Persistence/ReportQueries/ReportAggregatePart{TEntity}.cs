using System.Linq.Expressions;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>An aggregate of a checked query.</summary>
/// <param name="Function"><c>count</c>, <c>sum</c>, <c>average</c>, <c>min</c> or <c>max</c>.</param>
/// <param name="Field">The member; null for a count.</param>
/// <param name="Value">The aggregate over a group's rows, boxed; null for a count.</param>
public sealed record ReportAggregatePart<TEntity>(string Function, ReportField<TEntity>? Field, Expression<Func<IEnumerable<TEntity>, object?>>? Value);
