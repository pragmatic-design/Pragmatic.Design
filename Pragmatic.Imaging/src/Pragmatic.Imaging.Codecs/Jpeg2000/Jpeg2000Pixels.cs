using System.Numerics;
using System.Runtime.InteropServices;

namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     A decoded JPEG 2000 image as pixels: grey for one colour component, red, green and blue for three, inks for four,
///     opacity as alpha. Precision above 8 bits keeps 16 bits; a subsampled component gives each pixel the sample that
///     covers it on the reference grid; a signed component is shifted to start at 0; premultiplied colours are divided back.
/// </summary>
internal static class Jpeg2000Pixels
{
    /// <summary>
    ///     The pixels of <paramref name="image" />. Four colour components are CMYK: as inks in the four bytes of an RGBA pixel,
    ///     0 none, when <paramref name="inks" /> is set, for a CMYK profile to convert; otherwise as the uncalibrated colours
    ///     their inks leave, each channel the light its ink and the black ink let through. The pixels may be written over the
    ///     first component's samples and take them over, so the image is not read after; it is still disposed.
    /// </summary>
    /// <exception cref="ImageDecodeException">The image has no colour component, or two, or more than four.</exception>
    public static PixelBuffer ToPixelBuffer(Jpeg2000Image image, bool inks = false)
    {
        if (image.ColourSpace == Jpeg2000ColourSpace.Sycc)
            image = Jpeg2000Colour.ToRgb(image);
        var colours = image.Opacity >= 0 ? image.Components.Count - 1 : image.Components.Count;
        // An unnamed component after three or one colours is not opacity, and the image shows without it.
        colours = colours switch
        {
            >= 4 when image.ColourSpace == Jpeg2000ColourSpace.Cmyk || (image.ColourSpace == Jpeg2000ColourSpace.IccProfile && inks) => 4,
            >= 3 => 3,
            1 or 2 => 1,
            _ => throw new ImageDecodeException("JPEG 2000: the image has no colour component."),
        };
        var wide = false;
        for (var c = 0; c < colours; c++)
            wide |= image.Components[c].Precision > 8;
        var grey = colours == 1 && image.Opacity < 0;
        var format = (grey, wide) switch
        {
            (true, false) => PixelFormat.Gray8,
            (true, true) => PixelFormat.Gray16,
            (false, true) when colours != 4 => PixelFormat.Rgba16,
            _ => PixelFormat.Rgba8,
        };

        if (format == PixelFormat.Rgba8 && TryPackInPlace(image, colours) is { } packed)
            return packed;
        var output = new PixelBuffer(image.Width, image.Height, format);
        try
        {
            if (!TryFillBytes(image, output, colours))
                Fill(image, output, colours, inks);
            return output;
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }

    // The sample of a component that covers a point of the reference grid is the one at floor(point / step), held to the
    // samples the component has.
    private static void Fill(Jpeg2000Image image, PixelBuffer output, int colours, bool inks)
    {
        var channels = output.Format is PixelFormat.Gray8 or PixelFormat.Gray16 ? 1 : 4;
        var wide = output.Format is PixelFormat.Gray16 or PixelFormat.Rgba16;
        var high = wide ? 65535 : 255;
        long gridX0 = image.X0, gridY0 = image.Y0;
        var sources = new Jpeg2000Component?[4];
        for (var c = 0; c < Math.Min(colours, 4); c++)
            sources[c] = image.Components[c];
        var alpha = image.Opacity >= 0 ? image.Components[image.Opacity] : null;
        var columns = new int[5][];
        for (var c = 0; c < 4; c++)
            columns[c] = sources[c] is { } source ? Columns(source, gridX0, image.Width) : [];
        columns[4] = alpha is null ? [] : Columns(alpha, gridX0, image.Width);
        var values = new int[5];

        for (var y = 0; y < image.Height; y++)
        {
            var row = output.Row(y);
            var gridY = gridY0 + y;
            for (var x = 0; x < image.Width; x++)
            {
                for (var c = 0; c < 4; c++)
                    values[c] = sources[c] is { } source ? Scaled(source, source.Row(RowOf(source, gridY))[columns[c][x]], high) : 0;
                values[4] = alpha is null ? high : Scaled(alpha, alpha.Row(RowOf(alpha, gridY))[columns[4][x]], high);

                if (colours == 1)
                    values[1] = values[2] = values[0];
                else if (colours == 4 && !inks)
                    (values[0], values[1], values[2]) = (Light(values[0], values[3], high), Light(values[1], values[3], high), Light(values[2], values[3], high));
                else if (colours == 4)
                    values[4] = values[3];
                if (image.IsPremultiplied && alpha is not null && colours != 4)
                {
                    for (var c = 0; c < 3; c++)
                        values[c] = values[4] == 0 ? 0 : Math.Min(high, (values[c] * high + values[4] / 2) / values[4]);
                }

                for (var c = 0; c < channels; c++)
                {
                    var value = c == 3 ? values[4] : values[c];
                    if (wide)
                    {
                        var at = 2 * (x * channels + c);
                        row[at] = (byte)value;
                        row[at + 1] = (byte)(value >> 8);
                    }
                    else
                    {
                        row[x * channels + c] = (byte)value;
                    }
                }
            }
        }
    }

    // The common case, a sample per pixel in every channel and each an unsigned byte: copied channel by channel, row by
    // row, without the scaling and the reference grid. False, and nothing written, for any other image.
    private static bool TryFillBytes(Jpeg2000Image image, PixelBuffer output, int colours)
    {
        if (output.Format is not (PixelFormat.Rgba8 or PixelFormat.Gray8) || !AreBytes(image, colours))
            return false;
        var alpha = image.Opacity >= 0 ? image.Components[image.Opacity] : null;
        var channels = output.Format == PixelFormat.Gray8 ? 1 : 4;
        for (var y = 0; y < image.Height; y++)
        {
            var row = output.Row(y);
            if (channels == 1)
            {
                Narrow(image.Components[0].Row(y), row, 0, 1);
                continue;
            }

            var red = image.Components[0].Row(y);
            Pack(red, image.Components[colours == 1 ? 0 : 1].Row(y), image.Components[colours == 1 ? 0 : 2].Row(y),
                alpha is null ? default : alpha.Row(y), row);
        }

        return true;
    }

    // Whether every channel has a sample per pixel, each an unsigned byte, and no ink or premultiplied colour to undo.
    private static bool AreBytes(Jpeg2000Image image, int colours)
    {
        if (colours == 4 || image.IsPremultiplied)
            return false;
        var alpha = image.Opacity >= 0 ? image.Components[image.Opacity] : null;
        for (var c = 0; c < colours + (alpha is null ? 0 : 1); c++)
        {
            var component = c < colours ? image.Components[c] : alpha!;
            if (component.Precision != 8 || component.IsSigned || component.Dx != 1 || component.Dy != 1
                || component.Width != image.Width || component.Height != image.Height)
                return false;
        }

        return true;
    }

    // The common case once more, written over the first component's own samples: a decoder plane of 4-byte samples is
    // exactly the image's RGBA pixels, so they become the pixels and no second buffer is taken. Each pixel's word is built
    // from its samples before it is stored where the first of them was, and a later pixel's samples lie past it. The first
    // component is not read after; null, and nothing written, when its samples are not in a decoder plane.
    private static unsafe PixelBuffer? TryPackInPlace(Jpeg2000Image image, int colours)
    {
        if (!AreBytes(image, colours) || image.Components[0].Plane is not { } plane)
            return null;
        var alpha = image.Opacity >= 0 ? image.Components[image.Opacity] : null;
        var width = image.Width;
        for (var y = 0; y < image.Height; y++)
        {
            var red = image.Components[0].Row(y);
            Pack(red, image.Components[colours == 1 ? 0 : 1].Row(y), image.Components[colours == 1 ? 0 : 2].Row(y),
                alpha is null ? default : alpha.Row(y), MemoryMarshal.AsBytes(plane.Span.Slice(y * width, width)));
        }

        return new PixelBuffer(width, image.Height, PixelFormat.Rgba8, plane.Detach());
    }

    // Four channels, already held to 0..255 by the decoder, into the RGBA bytes of a row: each pixel built as one
    // little-endian word, a vector of them at a time. No alpha samples is opaque.
    private static void Pack(ReadOnlySpan<int> red, ReadOnlySpan<int> green, ReadOnlySpan<int> blue, ReadOnlySpan<int> alpha, Span<byte> row)
    {
        var x = 0;
        if (Vector.IsHardwareAccelerated && BitConverter.IsLittleEndian)
        {
            var words = MemoryMarshal.Cast<byte, int>(row);
            var opaque = new Vector<int>(255 << 24);
            for (; x <= red.Length - Vector<int>.Count; x += Vector<int>.Count)
            {
                var pixel = new Vector<int>(red[x..]) | Vector.ShiftLeft(new Vector<int>(green[x..]), 8)
                    | Vector.ShiftLeft(new Vector<int>(blue[x..]), 16)
                    | (alpha.IsEmpty ? opaque : Vector.ShiftLeft(new Vector<int>(alpha[x..]), 24));
                pixel.CopyTo(words[x..]);
            }
        }

        for (; x < red.Length; x++)
        {
            var at = 4 * x;
            row[at] = (byte)red[x];
            row[at + 1] = (byte)green[x];
            row[at + 2] = (byte)blue[x];
            row[at + 3] = alpha.IsEmpty ? (byte)255 : (byte)alpha[x];
        }
    }

    // Samples already held to 0..255 by the decoder, into every step-th byte of the row from the first.
    private static void Narrow(ReadOnlySpan<int> samples, Span<byte> row, int first, int step)
    {
        for (int x = 0, at = first; x < samples.Length; x++, at += step)
            row[at] = (byte)samples[x];
    }

    // The light an ink and the black ink let through, both 0 for none.
    private static int Light(int ink, int black, int high) => (high - ink) * (high - black) / high;

    // A sample from its precision to 0..high, a signed one shifted up by half its range first.
    private static int Scaled(Jpeg2000Component component, int sample, int high)
    {
        var precision = component.Precision;
        var max = (1L << precision) - 1;
        long value = component.IsSigned ? sample + (1L << (precision - 1)) : sample;
        value = Math.Clamp(value, 0, max);
        return (int)((value * high + max / 2) / max);
    }

    private static int[] Columns(Jpeg2000Component component, long gridX0, int width)
    {
        var columns = new int[width];
        for (var x = 0; x < width; x++)
            columns[x] = (int)Math.Clamp((gridX0 + x) / component.Dx - component.X0, 0, component.Width - 1);
        return columns;
    }

    private static int RowOf(Jpeg2000Component component, long gridY) => (int)Math.Clamp(gridY / component.Dy - component.Y0, 0, component.Height - 1);
}
