namespace Pragmatic.Pdf;

/// <summary>
///     Something painted onto existing pages by <see cref="PdfDocument.Stamp(IReadOnlyList{PdfStamp})" />: text, an image, or
///     both, placed by an anchor and a margin, turned, made translucent, drawn over the page's content or under it. In the
///     text, <c>{page}</c> and <c>{pages}</c> become the page's number and the page count, so one stamp numbers every page.
/// </summary>
/// <example>
///     <code>
/// document.Stamp([
///     new PdfStamp { Text = "Page {page} of {pages}", FontSize = 9 },
///     new PdfStamp { Text = "DRAFT", FontSize = 72, Color = PdfColor.Parse("#FF0000"), Opacity = 0.15, Rotation = 45, Anchor = PdfStampAnchor.Center, Underneath = true },
/// ]);
///     </code>
/// </example>
public sealed record PdfStamp
{
    /// <summary>The text; <c>{page}</c> and <c>{pages}</c> are filled in per page, and a line break starts a new line.</summary>
    public string? Text { get; init; }

    /// <summary>A PNG or JPEG, painted above the text when there is both. A JPEG is embedded as it is.</summary>
    public ReadOnlyMemory<byte>? Image { get; init; }

    /// <summary>The image's width in points; null for its height's share of the aspect ratio, or one point per pixel when both are null.</summary>
    public double? ImageWidth { get; init; }

    /// <summary>The image's height in points; null for its width's share of the aspect ratio, or one point per pixel when both are null.</summary>
    public double? ImageHeight { get; init; }

    /// <summary>
    ///     The font family, looked up among the machine's fonts; null, or a family the machine lacks, for the packaged Noto Sans,
    ///     which draws the same everywhere. A character the font lacks is drawn from Noto Sans.
    /// </summary>
    public string? FontFamily { get; init; }

    /// <summary>The text size in points.</summary>
    public double FontSize { get; init; } = 10;

    /// <summary>The text colour.</summary>
    public PdfColor Color { get; init; } = PdfColor.Black;

    /// <summary>From 0, invisible, to 1, opaque; 0.15 makes a faint watermark.</summary>
    public double Opacity { get; init; } = 1;

    /// <summary>Degrees counter-clockwise around the stamp's centre; 45 for a diagonal watermark.</summary>
    public double Rotation { get; init; }

    /// <summary>Where the stamp sits.</summary>
    public PdfStampAnchor Anchor { get; init; } = PdfStampAnchor.BottomCenter;

    /// <summary>The distance, in points, from the edge or edges the anchor names; not applied along a centred axis.</summary>
    public double Margin { get; init; } = 36;

    /// <summary>A further shift to the right, in points.</summary>
    public double OffsetX { get; init; }

    /// <summary>A further shift upwards, in points.</summary>
    public double OffsetY { get; init; }

    /// <summary>True to paint under the page's content, as a watermark behind the text; false paints over it.</summary>
    public bool Underneath { get; init; }

    /// <summary>The pages to stamp, numbered from 1; null for every page.</summary>
    public IReadOnlyList<int>? Pages { get; init; }
}
