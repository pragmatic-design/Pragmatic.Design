using System.Collections.Concurrent;
using Pragmatic.Specification;

namespace Pragmatic.Persistence.Documents;

/// <summary>
///     How a <see cref="DocUnitOfWork" /> reads the documents of an entity a specification matches, registered by the generated module start for
///     each <c>[Associates]</c> entity, as <c>SqlSpecificationReaders</c> on the Sql engine: what the save asks when it reads a record's links, or
///     the links a new one overlaps.
/// </summary>
/// <remarks>
///     The read goes through the entity's own repository on the unit of work, under the caller's filters, and tracks the documents: a link a delete
///     cascades to is removed in the same save.
/// </remarks>
public static class DocSpecificationReaders
{
    private static readonly ConcurrentDictionary<Type, Delegate> s_readers = new();

    /// <summary>Registers the reader of <typeparamref name="T" />; called by the generated module start.</summary>
    public static void Register<T>(Func<DocUnitOfWork, Specification<T>, CancellationToken, Task<List<T>>> reader) where T : class
    {
        ArgumentNullException.ThrowIfNull(reader);
        s_readers[typeof(T)] = reader;
    }

    /// <summary>The documents of <typeparamref name="T" /> the specification matches.</summary>
    /// <exception cref="InvalidOperationException">No reader is registered: the entity is not an association this engine persists.</exception>
    internal static Task<List<T>> ReadAsync<T>(DocUnitOfWork unitOfWork, Specification<T> spec, CancellationToken ct) where T : class
        => s_readers.TryGetValue(typeof(T), out var reader)
            ? ((Func<DocUnitOfWork, Specification<T>, CancellationToken, Task<List<T>>>)reader)(unitOfWork, spec, ct)
            : throw new InvalidOperationException($"No specification reader is registered for {typeof(T).Name}: the documents engine reads only the [Associates] entities it persists this way.");
}
