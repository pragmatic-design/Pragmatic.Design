namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>One step of a <see cref="VectorPath" />, and how many of its points it takes.</summary>
internal enum PathVerb : byte
{
    /// <summary>Starts a contour at one point.</summary>
    Move,

    /// <summary>A straight line to one point.</summary>
    Line,

    /// <summary>A quadratic Bézier: a control point, then the end.</summary>
    Quadratic,

    /// <summary>A cubic Bézier: two control points, then the end.</summary>
    Cubic,

    /// <summary>A line back to the contour's start, which ends it. No point.</summary>
    Close,
}
