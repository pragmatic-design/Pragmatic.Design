namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The colour conversions a decoded JP2 image may need to become red, green and blue: sYCC to RGB (IEC 61966-2-1
///     Amendment 1), with the colour differences of subsampled components taken from the sample that covers each luma
///     sample on the reference grid.
/// </summary>
internal static class Jpeg2000Colour
{
    /// <summary>
    ///     The image with its first three components converted from sYCC to RGB at the luma's size and precision, as OpenJPEG's
    ///     opj_decompress converts them; the components after them, opacity among them, are kept as they are.
    /// </summary>
    /// <exception cref="ImageDecodeException">The image has fewer than three components, or its luma is subsampled.</exception>
    public static Jpeg2000Image ToRgb(Jpeg2000Image image)
    {
        if (image.Components.Count < 3)
            throw new ImageDecodeException($"JPEG 2000: an sYCC image has {image.Components.Count} components, and the conversion needs three.");
        Jpeg2000Component luma = image.Components[0], blue = image.Components[1], red = image.Components[2];
        if (luma.IsSigned || blue.IsSigned || red.IsSigned)
            throw new ImageDecodeException("JPEG 2000: an sYCC image has signed components, which sYCC does not define.");

        var precision = luma.Precision;
        int high = (1 << precision) - 1, offset = 1 << (precision - 1);
        var info = luma.Info;
        var r = new int[luma.Samples.Length];
        var g = new int[luma.Samples.Length];
        var b = new int[luma.Samples.Length];
        var blueColumns = Columns(luma, blue);
        var redColumns = Columns(luma, red);
        for (var y = 0; y < luma.Height; y++)
        {
            var gridY = (luma.Y0 + y) * luma.Dy;
            var blueRow = blue.Row(Index(gridY, blue.Dy, blue.Y0, blue.Height));
            var redRow = red.Row(Index(gridY, red.Dy, red.Y0, red.Height));
            var lumaRow = luma.Row(y);
            for (var x = 0; x < luma.Width; x++)
            {
                var i = y * luma.Width + x;
                // OpenJPEG's coefficients, in double, truncated toward zero.
                int value = lumaRow[x], cb = blueRow[blueColumns[x]] - offset, cr = redRow[redColumns[x]] - offset;
                r[i] = Math.Clamp(value + (int)(1.402 * cr), 0, high);
                g[i] = Math.Clamp(value - (int)(0.344 * cb + 0.714 * cr), 0, high);
                b[i] = Math.Clamp(value + (int)(1.772 * cb), 0, high);
            }
        }

        var converted = new Jpeg2000Component[image.Components.Count];
        converted[0] = new Jpeg2000Component(luma.Width, luma.Height, info, r, luma.X0, luma.Y0);
        converted[1] = new Jpeg2000Component(luma.Width, luma.Height, info, g, luma.X0, luma.Y0);
        converted[2] = new Jpeg2000Component(luma.Width, luma.Height, info, b, luma.X0, luma.Y0);
        for (var c = 3; c < converted.Length; c++)
            converted[c] = image.Components[c];
        return new Jpeg2000Image(image.Width, image.Height, converted)
        {
            X0 = image.X0,
            Y0 = image.Y0,
            ColourSpace = Jpeg2000ColourSpace.Srgb,
            EnumeratedColourSpace = 16,
            IccProfile = image.IccProfile,
            Opacity = image.Opacity,
            IsPremultiplied = image.IsPremultiplied,
        };
    }

    // For each luma column, the column of the component whose sample covers it on the reference grid.
    private static int[] Columns(Jpeg2000Component luma, Jpeg2000Component component)
    {
        var columns = new int[luma.Width];
        for (var x = 0; x < columns.Length; x++)
            columns[x] = Index((luma.X0 + x) * luma.Dx, component.Dx, component.X0, component.Width);
        return columns;
    }

    private static int Index(long grid, int step, long origin, int count) => (int)Math.Clamp(grid / step - origin, 0, count - 1);
}
