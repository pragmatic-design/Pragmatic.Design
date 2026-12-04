using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     The shape a paint server paints: the element, where it is drawn, and its outline in its user units, whose bounding
///     box a server in <c>objectBoundingBox</c> units is laid out in, measured only when one asks.
/// </summary>
internal sealed class SvgPaintTarget(SvgFrame frame, SvgState state, VectorPath outline)
{
    private SvgBox? _box;
    private bool _measured;

    public SvgFrame Frame { get; } = frame;

    public SvgState State { get; } = state;

    public SvgBox? Box
    {
        get
        {
            if (!_measured)
            {
                _box = SvgBox.Of(outline, Matrix3x2.Identity);
                _measured = true;
            }

            return _box;
        }
    }
}
