using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>Receives a flattened path, one straight line at a time, each contour closed.</summary>
internal interface ILineSink
{
    void Add(Vector2 from, Vector2 to);

    /// <summary>
    ///     The contour the next line starts does not cross or touch itself: the stroker knows it of a band it can vouch for,
    ///     and the rasterizer then need not search its rows for overlaps (#1098). A sink that has no use for it ignores it.
    /// </summary>
    void DeclareSimple()
    {
    }
}
