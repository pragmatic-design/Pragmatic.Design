namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     How a path is stroked: its width in pixels, centred on the path; how it turns corners and how it ends; and an
///     optional dash pattern, as SVG and Skia take them.
/// </summary>
/// <param name="Width">The stroke's width in pixels, greater than zero.</param>
public sealed record StrokeStyle(float Width)
{
    /// <summary>How corners are turned. Miter by default, as SVG and Skia.</summary>
    public LineJoin Join { get; init; } = LineJoin.Miter;

    /// <summary>How open contours and dashes end. Butt by default, as SVG and Skia.</summary>
    public LineCap Cap { get; init; } = LineCap.Butt;

    /// <summary>The longest a miter may be, as a multiple of the width, before the corner is bevelled instead: at least 1, 4 by default as SVG and Skia.</summary>
    public float MiterLimit { get; init; } = 4f;

    /// <summary>
    ///     Lengths drawn and skipped in turn along each contour, starting with a drawn one; an odd number of them is
    ///     repeated once, as SVG does. Empty for a solid stroke. Each is zero or more, and at least one is more.
    /// </summary>
    public IReadOnlyList<float> Dashes { get; init; } = [];

    /// <summary>How far into the dash pattern each contour starts.</summary>
    public float DashOffset { get; init; }
}
