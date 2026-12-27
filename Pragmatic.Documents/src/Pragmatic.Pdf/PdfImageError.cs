using Pragmatic.Result;

namespace Pragmatic.Pdf;

/// <summary>
///     An extracted image that cannot be converted to a PNG: a colour space, sample depth or filter the conversion does not
///     handle, a JPEG too damaged to decode, or one larger than the limits the file was opened with allow to decode. The
///     image's samples are still in <see cref="PdfExtractedImage.Data" />.
/// </summary>
public sealed record PdfImageError : Error
{
    /// <summary>What was found, for a person.</summary>
    public required string Reason { get; init; }

    /// <inheritdoc />
    public override string Code => "PDF_IMAGE_NOT_CONVERTED";

    /// <inheritdoc />
    public override int StatusCode => 422;

    /// <inheritdoc />
    public override string Title => "The image cannot be converted";

    /// <inheritdoc />
    public override string? Description => Reason;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object>? Parameters => new Dictionary<string, object> { ["reason"] = Reason };
}
