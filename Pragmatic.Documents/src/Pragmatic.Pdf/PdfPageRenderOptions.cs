namespace Pragmatic.Pdf;

/// <summary>
///     How big a rendered page is: by resolution, or by a size in pixels the page fits within, its proportions kept. With
///     neither size set the page is drawn at <see cref="Dpi" />.
/// </summary>
public sealed record PdfPageRenderOptions
{
    /// <summary>Pixels per inch, 72 by default: one pixel to a point. Used when neither <see cref="Width" /> nor <see cref="Height" /> is set.</summary>
    public double Dpi { get; init; } = 72;

    /// <summary>The width in pixels the page is scaled to; with <see cref="Height" /> also set, the page fits within both.</summary>
    public int? Width { get; init; }

    /// <summary>The height in pixels the page is scaled to; with <see cref="Width" /> also set, the page fits within both.</summary>
    public int? Height { get; init; }

    /// <summary>
    ///     Whether the page's annotations, form fields included, are drawn over it from their appearance streams. False by
    ///     default: the page as its content draws it.
    /// </summary>
    public bool Annotations { get; init; }
}
