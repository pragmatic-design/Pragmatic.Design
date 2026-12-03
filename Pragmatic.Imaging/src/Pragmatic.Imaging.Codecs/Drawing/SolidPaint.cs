namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>One colour everywhere.</summary>
public sealed record SolidPaint(Rgba Colour) : Paint
{
    internal override void Shade(int y, int left, Span<float> rgba)
    {
        var (r, g, b, a) = (Colour.R / 255f, Colour.G / 255f, Colour.B / 255f, Colour.A / 255f);
        for (var i = 0; i < rgba.Length; i += 4)
        {
            rgba[i] = r;
            rgba[i + 1] = g;
            rgba[i + 2] = b;
            rgba[i + 3] = a;
        }
    }

    internal override void Validate()
    {
    }
}
