using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     One image drawn over another, in place: with an opacity and a <see cref="BlendMode" />, through a mask, or as a
///     watermark. The arithmetic is the W3C Compositing and Blending specification's, on straight colour scaled to 0..1, so
///     the two images may be of different formats: each is read in its own scale and the result written in the
///     destination's. A grey destination takes the result's BT.601 luma; one without alpha stays opaque.
/// </summary>
public static class ImageComposition
{
    /// <summary>
    ///     Draw <paramref name="overlay" /> over <paramref name="destination" /> with its top-left corner at
    ///     (<paramref name="x" />, <paramref name="y" />), which may lie outside: what falls off the destination is dropped.
    ///     The overlay's alpha, times <paramref name="opacity" />, says how much of the blend shows.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="opacity" /> is outside 0..1, or <paramref name="mode" /> is not a blend mode.</exception>
    public static void Composite(PixelBuffer destination, PixelBuffer overlay, int x, int y, float opacity = 1f, BlendMode mode = BlendMode.Normal)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(overlay);
        if (!(opacity >= 0f && opacity <= 1f))
            throw new ArgumentOutOfRangeException(nameof(opacity), opacity, "Opacity runs from 0 to 1.");
        // A range check, not Enum.IsDefined: that reads a cache the runtime holds weakly, rebuilt on the calling thread after
        // any collection, and a watermark composites a hundred tiles an image.
        if ((uint)mode > (uint)BlendMode.Lighten)
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Not a blend mode.");

        var left = (int)Math.Max(x, 0L);
        var right = (int)Math.Min((long)x + overlay.Width, destination.Width);
        var top = (int)Math.Max(y, 0L);
        var bottom = (int)Math.Min((long)y + overlay.Height, destination.Height);
        if (left >= right || top >= bottom || opacity == 0f)
            return;

        var width = right - left;
        var below = ArrayPool<float>.Shared.Rent(width * 4);
        var above = ArrayPool<float>.Shared.Rent(width * 4);
        try
        {
            var target = destination.Format;
            var source = overlay.Format;
            var targetScale = PixelRows.Scale(target);
            var sourceScale = PixelRows.Scale(source);
            for (var row = top; row < bottom; row++)
            {
                var pixels = destination.Row(row).Slice(left * destination.BytesPerPixel, width * destination.BytesPerPixel);
                PixelRows.Widen(target, pixels, below);
                PixelRows.Widen(source, overlay.Row(row - y).Slice((left - x) * overlay.BytesPerPixel, width * overlay.BytesPerPixel), above);
                BlendRow(below.AsSpan(0, width * 4), above, targetScale, sourceScale, opacity, mode, target.IsGray());
                PixelRows.Narrow(target, below, pixels);
            }
        }
        finally
        {
            ArrayPool<float>.Shared.Return(below);
            ArrayPool<float>.Shared.Return(above);
        }
    }

    /// <summary>
    ///     Multiply each pixel's alpha by <paramref name="mask" />'s value there: its Rec. 709 luma times its own alpha, so
    ///     white keeps a pixel, black and transparency remove it. Colour is kept.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown when the two differ in size, or <paramref name="image" />'s format has no alpha to hold the mask.</exception>
    public static void Mask(PixelBuffer image, PixelBuffer mask)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(mask);
        if (image.Width != mask.Width || image.Height != mask.Height)
            throw new ArgumentException($"The mask is {mask.Width}x{mask.Height}, the image {image.Width}x{image.Height}.", nameof(mask));
        if (!image.Format.HasAlpha())
            throw new ArgumentException($"{image.Format} has no alpha for the mask to change; convert to a format with alpha first.", nameof(image));

        var pixels = ArrayPool<float>.Shared.Rent(image.Width * 4);
        var values = ArrayPool<float>.Shared.Rent(image.Width * 4);
        try
        {
            var maskScale = PixelRows.Scale(mask.Format);
            var unit = 1f / (maskScale * maskScale);
            for (var y = 0; y < image.Height; y++)
            {
                var row = image.Row(y);
                PixelRows.Widen(image.Format, row, pixels);
                PixelRows.Widen(mask.Format, mask.Row(y), values);
                for (var i = 0; i < image.Width * 4; i += 4)
                {
                    var luma = 0.2126f * values[i] + 0.7152f * values[i + 1] + 0.0722f * values[i + 2];
                    pixels[i + 3] *= luma * values[i + 3] * unit;
                }

                PixelRows.Narrow(image.Format, pixels, row);
            }
        }
        finally
        {
            ArrayPool<float>.Shared.Return(pixels);
            ArrayPool<float>.Shared.Return(values);
        }
    }

    /// <summary>
    ///     Draw <paramref name="mark" /> over <paramref name="image" /> in plain source-over at <paramref name="opacity" />:
    ///     anchored <paramref name="margin" /> pixels in from the edges it is anchored to (centred on an axis it is not), or
    ///     tiled from the top-left corner with the margin before the first copy and between each.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown for a negative margin, an opacity outside 0..1, or a position that is not one of the values.</exception>
    public static void Watermark(PixelBuffer image, PixelBuffer mark, WatermarkPosition position, int margin = 0, float opacity = 1f)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(mark);
        ArgumentOutOfRangeException.ThrowIfNegative(margin);
        if (!(opacity >= 0f && opacity <= 1f))
            throw new ArgumentOutOfRangeException(nameof(opacity), opacity, "Opacity runs from 0 to 1.");
        if ((uint)position > (uint)WatermarkPosition.Tiled)
            throw new ArgumentOutOfRangeException(nameof(position), position, "Not a watermark position.");

        if (position == WatermarkPosition.Tiled)
        {
            var stepX = (long)mark.Width + margin;
            var stepY = (long)mark.Height + margin;
            for (long y = margin; y < image.Height; y += stepY)
            {
                for (long x = margin; x < image.Width; x += stepX)
                    Composite(image, mark, (int)x, (int)y, opacity);
            }

            return;
        }

        var column = (int)position % 3;
        var line = (int)position / 3;
        Composite(image, mark, Place(column, image.Width, mark.Width, margin), Place(line, image.Height, mark.Height, margin), opacity);
    }

    // 0 is the near edge, 1 the centre, 2 the far edge.
    private static int Place(int anchor, int size, int markSize, int margin) => anchor switch
    {
        0 => margin,
        1 => (size - markSize) / 2,
        _ => (int)Math.Clamp((long)size - markSize - margin, int.MinValue, int.MaxValue),
    };

    // W3C: the overlay's colour blended with the backdrop where the backdrop is there, Cs' = (1 - ab)·Cs + ab·B(Cb, Cs); then
    // source-over, co = as·Cs' + (1 - as)·ab·Cb and ao = as + ab·(1 - as); the result straight again, co / ao.
    private static void BlendRow(Span<float> below, ReadOnlySpan<float> above, float targetScale, float sourceScale, float opacity, BlendMode mode,
        bool gray)
    {
        var targetUnit = 1f / targetScale;
        var sourceUnit = opacity / sourceScale;
        var colourUnit = 1f / sourceScale;
        for (var i = 0; i < below.Length; i += 4)
        {
            var sa = above[i + 3] * sourceUnit;
            if (!(sa > 0f))
                continue;

            var ba = below[i + 3] * targetUnit;
            var outAlpha = sa + ba - sa * ba;
            var toTarget = targetScale / outAlpha;
            for (var c = 0; c < 3; c++)
            {
                var cs = above[i + c] * colourUnit;
                var cb = below[i + c] * targetUnit;
                var mixed = (1f - ba) * cs + ba * Blend(mode, cb, cs);
                below[i + c] = (sa * mixed + (1f - sa) * ba * cb) * toTarget;
            }

            below[i + 3] = outAlpha * targetScale;
            if (gray)
                below[i] =0.299f * below[i] + 0.587f * below[i + 1] + 0.114f * below[i + 2];
        }
    }

    // B(Cb, Cs) of each separable mode; the drawing paints mix through it too.
    internal static float Blend(BlendMode mode, float cb, float cs) => mode switch
    {
        BlendMode.Multiply => cb * cs,
        BlendMode.Screen => cb + cs - cb * cs,
        BlendMode.Overlay => cb <= 0.5f ? 2f * cb * cs : 1f - 2f * (1f - cb) * (1f - cs),
        BlendMode.Darken => MathF.Min(cb, cs),
        BlendMode.Lighten => MathF.Max(cb, cs),
        _ => cs,
    };
}
