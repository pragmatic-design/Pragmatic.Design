using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     What an element is drawn in: the transform from its user units to the image's pixels, the canvas, and the size of
///     the nearest viewport, which a percentage length is of.
/// </summary>
internal sealed record SvgState(Matrix3x2 Transform, SvgCanvas Canvas, float ViewportWidth, float ViewportHeight);
