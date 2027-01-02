namespace Pragmatic.Pdf;

/// <summary>
///     What <see cref="PdfDocument.ConvertToPdfA2b(PdfArchiveOptions?)" /> did: the file when nothing blocked it, what it
///     changed to get there, and what it could not change, each naming the object it is about.
/// </summary>
public sealed record PdfArchiveReport
{
    /// <summary>The converted file, or null when <see cref="Blocked" /> is not empty: nothing half converted is handed out.</summary>
    public byte[]? File { get; init; }

    /// <summary>What was changed, or would have been: a font embedded, the output intent added, a script removed.</summary>
    public IReadOnlyList<string> Changed { get; init; } = [];

    /// <summary>What no conversion can fix here, such as an encryption whose owner password was not given or a font with no substitute.</summary>
    public IReadOnlyList<string> Blocked { get; init; } = [];

    /// <summary>True when <see cref="File" /> was written.</summary>
    public bool Converted => File is not null;
}
