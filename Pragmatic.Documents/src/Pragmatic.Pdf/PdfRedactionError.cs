using Pragmatic.Result;

namespace Pragmatic.Pdf;

/// <summary>
///     Why <see cref="PdfDocument.ApplyRedactions" /> changed nothing: the file could not be read, or the result, read back,
///     still held something inside an area. The document is then as it was.
/// </summary>
public sealed record PdfRedactionError : Error
{
    /// <summary>What went wrong.</summary>
    public required string Reason { get; init; }

    /// <summary>What the read-back check found inside an area, one entry each, with its page; empty for a read failure.</summary>
    public IReadOnlyList<string> Leftovers { get; init; } = [];

    /// <inheritdoc />
    public override string Code => Leftovers.Count > 0 ? "PDF_REDACTION_INCOMPLETE" : "PDF_DAMAGED";

    /// <inheritdoc />
    public override int StatusCode => 422;

    /// <inheritdoc />
    public override string Title => "The PDF cannot be redacted";

    /// <inheritdoc />
    public override string? Description => Reason;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object>? Parameters => new Dictionary<string, object> { ["reason"] = Reason };

    /// <inheritdoc />
    public override void WriteExtensions(IDictionary<string, object?> extensions)
    {
        if (Leftovers.Count > 0)
            extensions["leftovers"] = Leftovers;
    }
}
