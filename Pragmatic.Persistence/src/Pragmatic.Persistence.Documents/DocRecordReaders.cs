using System.Collections.Concurrent;

namespace Pragmatic.Persistence.Documents;

/// <summary>
///     How a <see cref="DocUnitOfWork" /> reads a record by key, registered by the generated module start for each entity the save may have to read,
///     as <c>SqlRecordReaders</c> on the Sql engine: a <c>[Freezable]</c> parent, when it judges a child written while the parent may be frozen, and
///     each side of an <c>[Associates]</c> pair, when it judges a link.
/// </summary>
/// <remarks>
///     The read goes through the entity's own repository on the unit of work, under the caller's filters, and tracks the document.
/// </remarks>
public static class DocRecordReaders
{
    private static readonly ConcurrentDictionary<Type, Func<DocUnitOfWork, Guid, CancellationToken, Task<object?>>> s_readers = new();

    /// <summary>Registers the reader of an entity type; called by the generated module start.</summary>
    public static void Register(Type type, Func<DocUnitOfWork, Guid, CancellationToken, Task<object?>> reader)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(reader);
        s_readers[type] = reader;
    }

    /// <summary>The record of <paramref name="type" /> with <paramref name="key" />, or null when it is not there or no reader is registered.</summary>
    internal static Task<object?> ReadAsync(DocUnitOfWork unitOfWork, Type type, Guid key, CancellationToken ct)
        => s_readers.TryGetValue(type, out var reader) ? reader(unitOfWork, key, ct) : Task.FromResult<object?>(null);
}
