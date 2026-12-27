using Pragmatic.Result;

namespace Pragmatic.Pdf;

/// <summary>
///     A part of an opened file that could not be read when an operation needed it: an object damaged past repair, or one that
///     went past the <see cref="PdfReadLimits" /> the file was opened with. Opening reads the page tree; the rest of the file
///     (content, resources, annotations) is read when an operation reaches it, so a fault there surfaces then. The document is
///     left as it was before the operation.
/// </summary>
public sealed record PdfReadError : Error
{
    /// <summary>The limit the file went past; null when the part read was damaged.</summary>
    public PdfReadLimit? Limit { get; init; }

    /// <summary>What was found, for a person.</summary>
    public required string Reason { get; init; }

    /// <inheritdoc />
    public override string Code => Limit is null ? "PDF_DAMAGED" : "PDF_LIMIT_EXCEEDED";

    /// <inheritdoc />
    public override int StatusCode => 422;

    /// <inheritdoc />
    public override string Title => "The PDF cannot be read";

    /// <inheritdoc />
    public override string? Description => Reason;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object>? Parameters => new Dictionary<string, object> { ["reason"] = Reason };

    /// <inheritdoc />
    public override void WriteExtensions(IDictionary<string, object?> extensions)
    {
        if (Limit is { } limit)
            extensions["limit"] = limit.ToString();
    }
}
