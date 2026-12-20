using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Expressions;
using Pragmatic.Persistence.Sql;

namespace Pragmatic.Persistence.ReportQueries.Engines.Sql;

/// <summary>
///     Runs a report plan on the Sql engine: the plan composed over the boundary session's root of the entity, whose rules (the tenant's rows,
///     <c>[VisibleWhen]</c>, soft delete) the runtime planner applies to every statement, as it does to any chain.
/// </summary>
public sealed class SqlReportRunner(SqlSession session) : IReportRunner
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<ReportRow>> RunAsync<TEntity>(ReportPlan<TEntity> plan, int take, CancellationToken ct)
        where TEntity : class, IEntity
    {
        Ensure.Ensure.ThrowIfNull(plan);
        return await plan.Compose(session.Query<TEntity>(), take).ToListAsync(ct).ConfigureAwait(false);
    }
}
