using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Pdf.Rendering.Fonts;
using Pragmatic.Pdf.Rendering.Patterns;
using Pragmatic.Pdf.Rendering.Transparency;

namespace Pragmatic.Pdf.Rendering;

/// <summary>
///     The part of the graphics state (ISO 32000-1 §8.4.1) a page renderer reads: the transformation from user space to the
///     image's pixels, the colours and their spaces, the line parameters, the constant alphas, the blend mode and the soft
///     mask, the clip, and the text state
///     parameters of §9.3 (the text matrices are not part of it). <c>q</c> saves a
///     copy, <c>Q</c> puts it back; the clip chain itself is shared, never changed in place.
/// </summary>
internal sealed class RenderState
{
    public Matrix3x2 Ctm { get; set; } = Matrix3x2.Identity;

    public RenderColourSpace FillSpace { get; set; } = RenderColourSpace.DeviceGray;

    public RenderColourSpace StrokeSpace { get; set; } = RenderColourSpace.DeviceGray;

    public Rgba FillColour { get; set; } = new(0, 0, 0);

    public Rgba StrokeColour { get; set; } = new(0, 0, 0);

    /// <summary>The pattern fills paint with when <see cref="FillSpace" /> is a pattern space; null paints nothing.</summary>
    public RenderPattern? FillPattern { get; set; }

    /// <summary>The pattern strokes paint with when <see cref="StrokeSpace" /> is a pattern space; null paints nothing.</summary>
    public RenderPattern? StrokePattern { get; set; }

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

    /// <summary>How what is painted mixes with what is beneath it (<c>BM</c>).</summary>
    public PdfBlendMode BlendMode { get; set; } = PdfBlendMode.Normal;

    /// <summary>The soft mask what is painted shows through (<c>SMask</c>); null for none.</summary>
    public SoftMask? SoftMask { get; set; }

    /// <summary>The clip; null for the whole page.</summary>
    public ClipChain? Clip { get; set; }

    /// <summary>The font <c>Tf</c> selected, null before any or when the resources lack it.</summary>
    public RenderFont? Font { get; set; }

    public float FontSize { get; set; }

    /// <summary><c>Tc</c>, in unscaled text space units.</summary>
    public float CharSpacing { get; set; }

    /// <summary><c>Tw</c>, added to the advance of the single-byte code 32.</summary>
    public float WordSpacing { get; set; }

    /// <summary><c>Tz</c> over 100.</summary>
    public float HorizontalScale { get; set; } = 1f;

    /// <summary><c>TL</c>, the distance <c>T*</c> moves down.</summary>
    public float Leading { get; set; }

    /// <summary><c>Ts</c>, the baseline's distance up from where the text matrix puts it.</summary>
    public float Rise { get; set; }

    /// <summary><c>Tr</c>, 0 to 7: fill, stroke, both, neither, and the same four adding the glyphs to the clip.</summary>
    public int RenderMode { get; set; }

    public RenderState Clone() => (RenderState)MemberwiseClone();
}
