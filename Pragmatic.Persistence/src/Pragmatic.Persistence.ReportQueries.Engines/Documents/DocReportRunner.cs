using Pragmatic.Persistence.Documents;
using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Expressions;

namespace Pragmatic.Persistence.ReportQueries.Engines.Documents;

/// <summary>
///     Runs report plans on the documents engine, over the boundary's session, through the entity's typed run (<see cref="DocReportExecutors{TEntity}" />).
///     What the engine does not read is refused when a query is saved: a member one reference away, which is a join this runner does not write, and
///     any query on Cosmos DB, whose GROUP BY the engine does not translate.
/// </summary>
public sealed class DocReportRunner(DocSession session) : IReportRunner
{
    /// <inheritdoc />
    public Task<IReadOnlyList<ReportRow>> RunAsync<TEntity>(ReportPlan<TEntity> plan, int take, CancellationToken ct)
        where TEntity : class, IEntity
    {
        Ensure.Ensure.ThrowIfNull(plan);
        if (Refusal(plan) is { } refusal)
            throw new NotSupportedException(refusal);
        return DocReportExecutors<TEntity>.Run!(session, plan, take, ct);
    }

    /// <inheritdoc />
    public string? Refusal<TEntity>(ReportPlan<TEntity> plan)
        where TEntity : class, IEntity
    {
        Ensure.Ensure.ThrowIfNull(plan);
        if (session.Cosmos is not null)
            return "report queries run on MongoDB: the documents engine does not translate a GROUP BY for Cosmos DB";
        if (DocReportExecutors<TEntity>.Run is null)
            return $"'{plan.Source.Name}' is not compiled for the documents engine in this host";

        var reference = plan.Groups.Select(static g => (ReportField)g.Field)
            .Concat(plan.Aggregates.Where(static a => a.Field is not null).Select(static a => (ReportField)a.Field!))
            .FirstOrDefault(static f => f.Path.Contains('.', StringComparison.Ordinal));
        if (reference is not null)
            return $"'{reference.Name}' reads '{reference.Path}', one reference away: the documents engine stores a reference in its own collection, and a report does not join it";

        foreach (var filter in plan.Filters)
        {
            if (DocReportCondition.Of(filter) is not { } condition)
                return "a filter of the query is not one the documents engine reads";
            if (condition.Path.Contains('.', StringComparison.Ordinal))
                return $"the filter on '{condition.Path}' is one reference away: the documents engine stores a reference in its own collection, and a report does not join it";
        }

        return null;
    }
}
