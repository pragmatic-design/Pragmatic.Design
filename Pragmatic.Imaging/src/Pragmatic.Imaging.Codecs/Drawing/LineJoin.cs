namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>How a stroke turns a corner, on the outside of the turn.</summary>
public enum LineJoin
{
    /// <summary>The two edges carried on until they meet, while the point stays within <see cref="StrokeStyle.MiterLimit" />; beyond it, a bevel.</summary>
    Miter,

    /// <summary>An arc around the corner, of half the stroke's width.</summary>
    Round,

    /// <summary>The two edges' ends joined by a straight line.</summary>
    Bevel,
}
