namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     What a shape is filled or stroked with: a <see cref="SolidPaint" />, a <see cref="LinearGradient" />, a
///     <see cref="RadialGradient" /> or an <see cref="ImagePattern" />. Each pixel takes the paint's colour at its centre, in
///     straight 8-bit sRGB as Skia's paints give it. A plain <see cref="Rgba" /> converts to a solid paint.
/// </summary>
public abstract record Paint
{
    // Only the paints in this assembly: Shade is internal, so no other can be written.
    private protected Paint()
    {
    }

    public static implicit operator Paint(Rgba colour) => new SolidPaint(colour);

    /// <summary>
    ///     The straight colour of <c>rgba.Length / 4</c> pixels of row <paramref name="y" /> from pixel
    ///     <paramref name="left" /> on, each channel 0 to 1, sampled at each pixel's centre.
    /// </summary>
    internal abstract void Shade(int y, int left, Span<float> rgba);

    /// <summary>The paint as a draw shades it, with what it needs worked out once for the draw; most paints are their own.</summary>
    internal virtual Paint Prepared() => this;

    /// <summary>
    ///     Throws <see cref="ArgumentOutOfRangeException" /> for a value out of its range. Called at the draw, not at
    ///     construction, so a paint changed with <c>with</c> is checked too.
    /// </summary>
    internal abstract void Validate();
}
