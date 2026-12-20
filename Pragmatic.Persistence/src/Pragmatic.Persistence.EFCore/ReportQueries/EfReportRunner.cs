using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Expressions;
using Pragmatic.Persistence.ReportQueries;
using Pragmatic.Persistence.Repository;

namespace Pragmatic.Persistence.EFCore.ReportQueries;

/// <summary>
///     Runs report queries of a boundary EF Core persists, over each entity's repository: <see cref="IReadRepository{TEntity}.Query" /> is the
///     rows any query of the boundary reads, with the tenant's filter, the visibility rules and the soft-delete filter already applied, so a
///     report cannot see a row the caller could not list.
/// </summary>
public sealed class EfReportRunner(IServiceProvider services) : IReportRunner
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<ReportRow>> RunAsync<TEntity>(ReportPlan<TEntity> plan, int take, CancellationToken ct)
        where TEntity : class, IEntity
    {
        Ensure.Ensure.ThrowIfNull(plan);
        var root = services.GetRequiredService<IReadRepository<TEntity>>().Query().AsNoTracking();
        return await plan.Compose(root, take).ToListAsync(ct).ConfigureAwait(false);
    }
}
