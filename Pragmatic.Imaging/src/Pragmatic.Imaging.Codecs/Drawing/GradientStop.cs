namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>A colour at a point of a gradient, <paramref name="Offset" /> from 0 at its start to 1 at its end.</summary>
public readonly record struct GradientStop(float Offset, Rgba Colour);
