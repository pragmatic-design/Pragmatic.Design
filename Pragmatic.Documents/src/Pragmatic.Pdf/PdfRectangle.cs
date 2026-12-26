namespace Pragmatic.Pdf;

/// <summary>
///     A rectangle in PDF user space, in points (1/72 inch), with the origin at the bottom left: a page's media or crop box.
///     Always normalized, so <see cref="Left" /> ≤ <see cref="Right" /> and <see cref="Bottom" /> ≤ <see cref="Top" />
///     whichever corners the file named.
/// </summary>
public readonly record struct PdfRectangle(double Left, double Bottom, double Right, double Top)
{
    /// <summary>The width, in points.</summary>
    public double Width => Right - Left;

    /// <summary>The height, in points.</summary>
    public double Height => Top - Bottom;

    /// <summary>The rectangle between two corners given in any order.</summary>
    public static PdfRectangle FromCorners(double x1, double y1, double x2, double y2)
        => new(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2));
}
