namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>Which points a filled path covers, from the number of times its contours wind around them.</summary>
public enum FillRule
{
    /// <summary>A point is inside when the contours wind around it a non-zero number of times, counting each direction's sign.</summary>
    NonZero,

    /// <summary>A point is inside when a ray from it crosses the contours an odd number of times.</summary>
    EvenOdd,
}
