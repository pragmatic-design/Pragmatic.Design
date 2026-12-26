namespace Pragmatic.Documents.Pdf.Tests.Parity;

/// <summary>
///     What an operation produced: its page count and a fingerprint of each page's text as PdfPig reads it
///     (none for a count), or the failure it reported instead.
/// </summary>
internal sealed record OperationOutcome(int PageCount, string[] Texts, string? Failure = null)
{
    public static OperationOutcome Failed(string message) => new(0, [], message);

    public bool SameAs(OperationOutcome other) =>
        Failure is null && other.Failure is null && PageCount == other.PageCount && Texts.AsSpan().SequenceEqual(other.Texts);

    public override string ToString() => Failure is not null ? $"failed: {Failure}" : $"{PageCount} pages [{string.Join(", ", Texts)}]";
}
