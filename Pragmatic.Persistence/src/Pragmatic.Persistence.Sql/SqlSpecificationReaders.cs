using System.Collections.Concurrent;
using Pragmatic.Specification;

namespace Pragmatic.Persistence.Sql;

/// <summary>
///     How a <see cref="SqlUnitOfWork" /> reads the rows of an entity a specification matches, registered by the generated module start for each
///     <c>[Associates]</c> entity: what the save asks when it reads a record's links, or the links a new one overlaps.
/// </summary>
/// <remarks>
///     Static, as <see cref="SqlRecordReaders" /> is. The read goes through the entity's own repository on the unit of work, under the caller's
///     filters, and tracks the rows: a link a delete cascades to is removed in the same save.
/// </remarks>
public static class SqlSpecificationReaders
{
    private static readonly ConcurrentDictionary<Type, Delegate> s_readers = new();

    /// <summary>Registers the reader of <typeparamref name="T" />; called by the generated module start.</summary>
    public static void Register<T>(Func<SqlUnitOfWork, Specification<T>, CancellationToken, Task<List<T>>> reader) where T : class
    {
        ArgumentNullException.ThrowIfNull(reader);
        s_readers[typeof(T)] = reader;
    }

    /// <summary>The rows of <typeparamref name="T" /> the specification matches.</summary>
    /// <exception cref="InvalidOperationException">No reader is registered: the entity is not an association this engine persists.</exception>
    internal static Task<List<T>> ReadAsync<T>(SqlUnitOfWork unitOfWork, Specification<T> spec, CancellationToken ct) where T : class
        => s_readers.TryGetValue(typeof(T), out var reader)
            ? ((Func<SqlUnitOfWork, Specification<T>, CancellationToken, Task<List<T>>>)reader)(unitOfWork, spec, ct)
            : throw new InvalidOperationException($"No specification reader is registered for {typeof(T).Name}: the Sql engine reads only the [Associates] entities it persists this way.");
}
