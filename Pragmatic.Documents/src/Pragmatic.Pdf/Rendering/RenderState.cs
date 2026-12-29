using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Pdf.Rendering;

/// <summary>
///     The part of the graphics state (ISO 32000-1 §8.4.1) a page renderer reads: the transformation from user space to the
///     image's pixels, the colours and their spaces, the line parameters, the constant alphas, and the clip. <c>q</c> saves a
///     copy, <c>Q</c> puts it back; the clip chain itself is shared, never changed in place.
/// </summary>
internal sealed class RenderState
{
    public Matrix3x2 Ctm { get; set; } = Matrix3x2.Identity;

    public RenderColourSpace FillSpace { get; set; } = RenderColourSpace.DeviceGray;

    public RenderColourSpace StrokeSpace { get; set; } = RenderColourSpace.DeviceGray;

    public Rgba FillColour { get; set; } = new(0, 0, 0);

    public Rgba StrokeColour { get; set; } = new(0, 0, 0);

    public float LineWidth { get; set; } = 1f;

    public LineCap Cap { get; set; } = LineCap.Butt;

    public LineJoin Join { get; set; } = LineJoin.Miter;

    public float MiterLimit { get; set; } = 10f;

    public float[] Dashes { get; set; } = [];

    public float DashPhase { get; set; }

    /// <summary>The constant alpha of fills (<c>ca</c>), 0 to 1.</summary>
    public float FillAlpha { get; set; } = 1f;

    /// <summary>The constant alpha of strokes (<c>CA</c>), 0 to 1.</summary>
    public float StrokeAlpha { get; set; } = 1f;

    /// <summary>The clip; null for the whole page.</summary>
    public ClipChain? Clip { get; set; }

    public RenderState Clone() => (RenderState)MemberwiseClone();
}
