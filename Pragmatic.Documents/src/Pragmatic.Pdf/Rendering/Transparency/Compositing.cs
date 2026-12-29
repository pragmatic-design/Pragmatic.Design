using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Pdf.Rendering.Transparency;

/// <summary>
///     Puts a layer of straight 8-bit RGBA onto another (ISO 32000-1 §11.3.6): the layer's alpha scaled by a constant and by a
///     soft mask, its colour blended with the backdrop by a blend mode, the result composited source over.
/// </summary>
internal static class Compositing
{
    /// <param name="destination">The backdrop, changed in place.</param>
    /// <param name="source">The layer, the same size; cleared inside <paramref name="area" /> when <paramref name="clearSource" />.</param>
    /// <param name="area">The pixels to composite; the layer is transparent outside it.</param>
    /// <param name="mode">How the layer's colour mixes with the backdrop's.</param>
    /// <param name="opacity">A constant alpha, 0 to 1.</param>
    /// <param name="mask">A soft mask over the page, null for none.</param>
    /// <param name="clearSource">Whether to leave the layer transparent again, for the next painting through it.</param>
    public static void Composite(PixelBuffer destination, PixelBuffer source, PixelRectangle area, PdfBlendMode mode, float opacity, SoftMask? mask,
        bool clearSource)
    {
        for (var y = area.Top; y < area.Bottom; y++)
        {
            var to = destination.Row(y);
            var from = source.Row(y);
            var shown = mask is null ? default : mask.Row(y);
            for (var x = area.Left; x < area.Right; x++)
            {
                var o = x * 4;
                var sourceAlpha = from[o + 3] / 255f * opacity * (mask is null ? 1f : shown[x] / 255f);
                if (sourceAlpha > 0)
                    Put(to.Slice(o, 4), from.Slice(o, 4), sourceAlpha, mode);
                if (clearSource)
                    from.Slice(o, 4).Clear();
            }
        }
    }

    private static void Put(Span<byte> to, ReadOnlySpan<byte> from, float sourceAlpha, PdfBlendMode mode)
    {
        var backdropAlpha = to[3] / 255f;
        var source = new Vector3(from[0], from[1], from[2]) / 255f;
        var backdrop = new Vector3(to[0], to[1], to[2]) / 255f;
        var blended = mode == PdfBlendMode.Normal || backdropAlpha <= 0 ? source : BlendFunctions.Blend(mode, backdrop, source);
        var alpha = sourceAlpha + backdropAlpha * (1 - sourceAlpha);
        var colour = ((1 - sourceAlpha) * backdropAlpha * backdrop + sourceAlpha * ((1 - backdropAlpha) * source + backdropAlpha * blended)) / alpha;
        to[0] = Channel(colour.X);
        to[1] = Channel(colour.Y);
        to[2] = Channel(colour.Z);
        to[3] = Channel(alpha);
    }

    private static byte Channel(float value) => (byte)Math.Clamp((int)(value * 255 + 0.5f), 0, 255);
}
