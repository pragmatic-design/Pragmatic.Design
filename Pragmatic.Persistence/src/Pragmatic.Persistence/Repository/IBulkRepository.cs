using Pragmatic.Specification;

namespace Pragmatic.Persistence.Repository;

/// <summary>
///     Set-based writes over an entity's rows, without loading them: an update and a delete of the rows a specification selects, and an
///     insert and an upsert of many rows at once.
/// </summary>
/// <typeparam name="TEntity">The entity.</typeparam>
/// <remarks>
///     <para>
///         Declared here, where there is no EF Core, so that code written against it does not depend on the persistence. EF Core's
///         generated repository implements it, translating the update to <c>ExecuteUpdate</c>. The Sql engine's does too: there the update
///         and the delete are compiled where they are called (a call the generator did not see, through a method group or in an assembly it
///         does not run on, throws <see cref="NotSupportedException" />), and a <c>[RollUp]</c> participant's are refused at build. The
///         documents engine's too: the update is compiled where it is called, as on the Sql engine; MongoDB runs it as one command, Cosmos DB,
///         which writes a document by its id, one document at a time and not atomically.
///     </para>
///     <para>
///         The entity's rules hold as on any write: the delete of a <c>[SoftDelete]</c> entity marks the rows, the read filters select them.
///     </para>
/// </remarks>
public interface IBulkRepository<TEntity>
    where TEntity : class
{
    /// <summary>Updates the rows <paramref name="filter" /> selects, setting what <paramref name="set" /> names; returns how many.</summary>
    /// <param name="filter">The rows to update.</param>
    /// <param name="set">
    ///     The values, as a chain: <c>s =&gt; s.SetProperty(o =&gt; o.Status, OrderStatus.Closed).SetProperty(o =&gt; o.ClosedAt, now)</c>.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    Task<int> BulkUpdateAsync(ISpecification<TEntity> filter, Action<IBulkSetters<TEntity>> set, CancellationToken ct = default);

    /// <summary>Deletes the rows <paramref name="filter" /> selects (marks them, on a <c>[SoftDelete]</c> entity); returns how many.</summary>
    Task<int> BulkDeleteAsync(ISpecification<TEntity> filter, CancellationToken ct = default);

    /// <summary>Inserts the rows in batches; returns how many.</summary>
    Task<int> BulkInsertAsync(IReadOnlyList<TEntity> entities, CancellationToken ct);

    /// <summary>Inserts the rows, or updates the ones whose key is there, in batches; returns how many.</summary>
    Task<int> BulkUpsertAsync(IReadOnlyList<TEntity> entities, CancellationToken ct);

    /// <summary>
    ///     Inserts <paramref name="entity" />, or updates the row whose <c>[LogicKey]</c> it carries; returns how many rows it wrote.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The row is matched by the entity's domain key, not by its primary key: an update keeps the key the row already has. EF
    ///         Core writes it as one MERGE or ON CONFLICT on the unique index that holds the key; the Sql and documents engines read the
    ///         row by the key, with the caller's filters, and then insert or update it in one transaction. Either way the match is the
    ///         index's: the tenant's row with that key, among the rows not soft-deleted. A deleted row, or another tenant's, is left as it
    ///         is and a new row inserted beside it.
    ///     </para>
    ///     <para>
    ///         A row another filter hides from the caller (an owner's, a scope's) is outside the Sql and documents engines' read, so
    ///         the insert is refused by the unique index; EF Core's statement does not apply those filters and updates it.
    ///     </para>
    ///     <para>
    ///         Only for an entity that declares a <c>[LogicKey]</c>: a call on any other is refused at build (<c>PRAG0689</c>), and
    ///         one the analyzer did not see throws <see cref="NotSupportedException" />.
    ///     </para>
    /// </remarks>
    /// <param name="entity">The entity to write.</param>
    /// <param name="ct">Cancellation token.</param>
    Task<int> UpsertByLogicKeyAsync(TEntity entity, CancellationToken ct = default);
}
