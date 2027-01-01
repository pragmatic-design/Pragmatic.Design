namespace Pragmatic.Pdf;

/// <summary>
///     An action a field or one of its widgets carries: read, listed and kept through fills and incremental saves, never run.
///     This library executes no script and submits nothing.
/// </summary>
public sealed record PdfFieldAction
{
    /// <summary>What sets the action off.</summary>
    public required PdfFieldTrigger Trigger { get; init; }

    /// <summary>The action's type, as the file names it: <c>JavaScript</c>, <c>SubmitForm</c>, <c>ResetForm</c>, <c>URI</c>, …</summary>
    public required string Kind { get; init; }

    /// <summary>The script of a JavaScript action; null for the other kinds.</summary>
    public string? Script { get; init; }

    /// <summary>Where a submit or import action sends or reads the data, or the address of a URI action; null for the other kinds.</summary>
    public string? Target { get; init; }
}
