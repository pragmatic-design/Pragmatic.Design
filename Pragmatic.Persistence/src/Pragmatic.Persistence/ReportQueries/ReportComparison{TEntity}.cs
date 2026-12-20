using System.Linq.Expressions;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>What a filter on a member became: the predicate, or why it was refused.</summary>
/// <param name="Predicate">The condition on <typeparamref name="TEntity" />; null when refused.</param>
/// <param name="Refusal">Why the filter cannot be applied; null when it can.</param>
public readonly record struct ReportComparison<TEntity>(Expression<Func<TEntity, bool>>? Predicate, string? Refusal)
{
    /// <summary>A refusal.</summary>
    public static ReportComparison<TEntity> Refused(string reason) => new(null, reason);
}
