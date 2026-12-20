using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Expressions;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     Runs report queries on the store of an <see cref="EnableReportQueriesAttribute" /> boundary, keyed in the container by the boundary's
///     type: EF Core's over the entity's repository, the Sql engine's over the boundary's session, the documents engine's through the generated
///     pipeline. Each reads the entity's rows as any query of the boundary does, with the tenant's filter and the visibility rules.
/// </summary>
public interface IReportRunner
{
    /// <summary>The rows of <paramref name="plan" />, at most <paramref name="take" />, before any value is converted.</summary>
    Task<IReadOnlyList<ReportRow>> RunAsync<TEntity>(ReportPlan<TEntity> plan, int take, CancellationToken ct)
        where TEntity : class, IEntity;

    /// <summary>
    ///     Why this engine cannot run <paramref name="plan" />, or null when it can: a query is refused when it is saved, naming what the engine
    ///     does not read, rather than failing each time it runs.
    /// </summary>
    string? Refusal<TEntity>(ReportPlan<TEntity> plan)
        where TEntity : class, IEntity
        => null;
}
