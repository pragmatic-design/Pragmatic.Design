namespace Pragmatic.Pdf;

/// <summary>
///     The fields a signature locks (ISO 32000-1 §12.7.5.5 and §12.8.2.4, FieldMDP): a change to one of them after the signing
///     is reported as forbidden. Written on a new signature field as its <c>/Lock</c> and in the signature as its FieldMDP
///     reference.
/// </summary>
public sealed record PdfFieldLock
{
    /// <summary>Which fields are locked.</summary>
    public required PdfFieldLockAction Action { get; init; }

    /// <summary>The full names of the fields locked, or left out with <see cref="PdfFieldLockAction.Exclude" />; empty with <see cref="PdfFieldLockAction.All" />.</summary>
    public IReadOnlyList<string> Fields { get; init; } = [];

    /// <summary>Every field of the form locked.</summary>
    public static PdfFieldLock All { get; } = new() { Action = PdfFieldLockAction.All };

    /// <summary>The fields named locked.</summary>
    public static PdfFieldLock Only(params IReadOnlyList<string> fields) => new() { Action = PdfFieldLockAction.Include, Fields = Copy(fields) };

    /// <summary>Every field locked but the ones named.</summary>
    public static PdfFieldLock AllExcept(params IReadOnlyList<string> fields) => new() { Action = PdfFieldLockAction.Exclude, Fields = Copy(fields) };

    /// <summary>Whether the lock covers the field of that full name.</summary>
    public bool Locks(string field) => Action switch
    {
        PdfFieldLockAction.All => true,
        PdfFieldLockAction.Include => Fields.Contains(field, StringComparer.Ordinal),
        _ => !Fields.Contains(field, StringComparer.Ordinal),
    };

    private static string[] Copy(IReadOnlyList<string> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        return [.. fields];
    }
}
