using Pragmatic.Persistence.Documents;
using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Expressions;

namespace Pragmatic.Persistence.ReportQueries.Engines.Documents;

/// <summary>
///     The documents engine's run of a report plan over <typeparamref name="TEntity" />. A runner sees an entity as <see cref="IEntity" />, and the
///     documents engine runs only an <see cref="IDocumentEntity{TSelf}" />: the generated catalog of the assembly that compiles the entity for the
///     documents engine sets <see cref="Run" /> to <see cref="DocReportExecution.RunAsync{TEntity}" />, typed, when the assembly loads.
/// </summary>
/// <typeparam name="TEntity">The entity.</typeparam>
public static class DocReportExecutors<TEntity> where TEntity : class, IEntity
{
    /// <summary>The run of a plan over the entity's collection; null when no catalog compiled the entity for the documents engine.</summary>
    public static Func<DocSession, ReportPlan<TEntity>, int, CancellationToken, Task<IReadOnlyList<ReportRow>>>? Run { get; set; }
}
