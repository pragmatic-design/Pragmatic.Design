namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     The part of an <see cref="EdgeLine" /> within one row of pixels: from <see cref="Top" /> down to <see cref="Bottom" />,
///     at <see cref="X" /> where it starts and <see cref="XBottom" /> where it ends, each worked out from the line as
///     <see cref="CoverageRasterizer" /> works them out, so a row deposited from its segments is the row deposited from its lines.
/// </summary>
internal readonly record struct RowSegment(float Top, float Bottom, float X, float XBottom, float Slope, float Winding)
{
    public float At(float y) => X + (y - Top) * Slope;
}
