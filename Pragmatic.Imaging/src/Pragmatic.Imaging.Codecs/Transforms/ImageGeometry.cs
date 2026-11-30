namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     Geometry beyond right angles: rotation by any angle, affine and perspective transforms, padding to a larger canvas, and
///     trimming a uniform border. Each returns a new image in the source's format.
/// </summary>
/// <remarks>
///     Transforms sample bilinearly through <see cref="PixelWarp" />, with pixel centres at integer coordinates and the
///     background where the source does not reach, as scikit-image's <c>warp</c> does; the sum is premultiplied, so a
///     transparent background leaves edges their colour.
/// </remarks>
public static class ImageGeometry
{
    /// <summary>
    ///     Rotates clockwise by <paramref name="degrees" /> about the image's centre. With <paramref name="expand" /> the canvas
    ///     grows to hold every rotated pixel centre, sized as scikit-image's <c>rotate(resize=True)</c> sizes it; without, it
    ///     keeps the image's size and crops the corners. What the image does not cover is <paramref name="background" />.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The angle is NaN or infinite.</exception>
    public static PixelBuffer Rotate(PixelBuffer source, float degrees, Rgba background, bool expand = true)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!float.IsFinite(degrees))
            throw new ArgumentOutOfRangeException(nameof(degrees), degrees, "Must be a finite angle.");

        var radians = degrees * Math.PI / 180.0;
        double cos = Math.Cos(radians), sin = Math.Sin(radians);
        double cx = (source.Width - 1) / 2.0, cy = (source.Height - 1) / 2.0;
        // Forward, about the centre: p' = R (p - c) + c, R clockwise in y-down coordinates.
        double Fx(double x, double y) => cos * (x - cx) - sin * (y - cy) + cx;
        double Fy(double x, double y) => sin * (x - cx) + cos * (y - cy) + cy;

        int width = source.Width, height = source.Height;
        double offsetX = 0, offsetY = 0;
        if (expand)
        {
            double w = source.Width - 1, h = source.Height - 1;
            ReadOnlySpan<double> xs = [Fx(0, 0), Fx(0, h), Fx(w, h), Fx(w, 0)];
            ReadOnlySpan<double> ys = [Fy(0, 0), Fy(0, h), Fy(w, h), Fy(w, 0)];
            double minX = Min(xs), maxX = Max(xs), minY = Min(ys), maxY = Max(ys);
            width = Math.Max(1, (int)Math.Round(maxX - minX + 1, MidpointRounding.ToEven));
            height = Math.Max(1, (int)Math.Round(maxY - minY + 1, MidpointRounding.ToEven));
            offsetX = minX;
            offsetY = minY;
        }

        // Inverse: p = Rᵀ (p' + offset - c) + c.
        ReadOnlySpan<double> inverse =
        [
            cos, sin, cos * (offsetX - cx) + sin * (offsetY - cy) + cx,
            -sin, cos, -sin * (offsetX - cx) + cos * (offsetY - cy) + cy,
            0, 0, 1,
        ];
        return PixelWarp.Warp(source, inverse, width, height, background);
    }

    /// <summary>
    ///     An affine transform onto a <paramref name="width" /> × <paramref name="height" /> canvas: the source pixel (x, y)
    ///     lands at <c>(m11·x + m12·y + m13, m21·x + m22·y + m23)</c>, <paramref name="matrix" /> holding those six in that
    ///     order.
    /// </summary>
    /// <exception cref="ArgumentException">The matrix does not have six finite entries, or cannot be inverted.</exception>
    public static PixelBuffer Affine(PixelBuffer source, ReadOnlySpan<double> matrix, int width, int height, Rgba background)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (matrix.Length != 6 || !AllFinite(matrix))
            throw new ArgumentException("An affine transform is six finite numbers.", nameof(matrix));
        RequireCanvas(width, height);
        ReadOnlySpan<double> forward = [matrix[0], matrix[1], matrix[2], matrix[3], matrix[4], matrix[5], 0, 0, 1];
        Span<double> inverse = stackalloc double[9];
        if (!Invert(forward, inverse))
            throw new ArgumentException("The transform collapses the image and cannot be inverted.", nameof(matrix));
        return PixelWarp.Warp(source, inverse, width, height, background);
    }

    /// <summary>
    ///     A perspective transform that moves the image's corners (top-left, top-right, bottom-right, bottom-left, pixel
    ///     centres) to <paramref name="corners" />, on a canvas of the image's size: what straightens a photographed page, or
    ///     tilts a flat one.
    /// </summary>
    /// <exception cref="ArgumentException">Not four finite corners, or corners that make no quadrilateral.</exception>
    public static PixelBuffer Perspective(PixelBuffer source, ReadOnlySpan<(double X, double Y)> corners, Rgba background)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (corners.Length != 4)
            throw new ArgumentException("A perspective takes four corners.", nameof(corners));
        double w = source.Width - 1, h = source.Height - 1;
        ReadOnlySpan<(double X, double Y)> from = [(0, 0), (w, 0), (w, h), (0, h)];
        Span<double> forward = stackalloc double[9];
        if (!Homography.Solve(from, corners, forward))
            throw new ArgumentException("The corners make no quadrilateral the image can be mapped onto.", nameof(corners));
        Span<double> inverse = stackalloc double[9];
        if (!Invert(forward, inverse))
            throw new ArgumentException("The transform collapses the image and cannot be inverted.", nameof(corners));
        return PixelWarp.Warp(source, inverse, source.Width, source.Height, background);
    }

    /// <summary>The image on a larger canvas of <paramref name="colour" />, with the margins given on each side.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A margin is negative.</exception>
    public static PixelBuffer Pad(PixelBuffer source, int left, int top, int right, int bottom, Rgba colour)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(left);
        ArgumentOutOfRangeException.ThrowIfNegative(top);
        ArgumentOutOfRangeException.ThrowIfNegative(right);
        ArgumentOutOfRangeException.ThrowIfNegative(bottom);
        var output = new PixelBuffer(source.Width + left + right, source.Height + top + bottom, source.Format);
        try
        {
            Fill(output, colour);
            var bytes = source.BytesPerPixel;
            for (var y = 0; y < source.Height; y++)
                source.Row(y).CopyTo(output.Row(y + top).Slice(left * bytes));
            return output;
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     The image without the border of the top-left pixel's colour: every row and column at an edge whose channels, alpha
    ///     included, are all within <paramref name="tolerance" /> 8-bit steps of it is cut. An image that is that colour
    ///     throughout comes back as it is, as a copy.
    /// </summary>
    public static PixelBuffer Trim(PixelBuffer source, byte tolerance = 0)
    {
        ArgumentNullException.ThrowIfNull(source);
        var scale = PixelRows.Scale(source.Format);
        var limit = tolerance / 255f * scale;
        var floats = System.Buffers.ArrayPool<float>.Shared.Rent(source.Width * 4);
        try
        {
            var row = floats.AsSpan(0, source.Width * 4);
            PixelRows.Widen(source.Format, source.Row(0), row);
            Span<float> border = [row[0], row[1], row[2], row[3]];
            int left = source.Width, right = -1, top = source.Height, bottom = -1;
            for (var y = 0; y < source.Height; y++)
            {
                PixelRows.Widen(source.Format, source.Row(y), row);
                for (var x = 0; x < source.Width; x++)
                {
                    var p = row.Slice(x * 4, 4);
                    if (Math.Abs(p[0] - border[0]) <= limit && Math.Abs(p[1] - border[1]) <= limit
                        && Math.Abs(p[2] - border[2]) <= limit && Math.Abs(p[3] - border[3]) <= limit)
                        continue;
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }

            return right < 0
                ? PixelGeometry.Crop(source, 0, 0, source.Width, source.Height)
                : PixelGeometry.Crop(source, left, top, right - left + 1, bottom - top + 1);
        }
        finally
        {
            System.Buffers.ArrayPool<float>.Shared.Return(floats);
        }
    }

    private static void Fill(PixelBuffer image, Rgba colour)
    {
        var scale = PixelRows.Scale(image.Format);
        var floats = System.Buffers.ArrayPool<float>.Shared.Rent(image.Width * 4);
        try
        {
            var row = floats.AsSpan(0, image.Width * 4);
            for (var x = 0; x < image.Width; x++)
            {
                row[x * 4] = colour.R / 255f * scale;
                row[x * 4 + 1] = colour.G / 255f * scale;
                row[x * 4 + 2] = colour.B / 255f * scale;
                row[x * 4 + 3] = colour.A / 255f * scale;
            }

            PixelRows.Narrow(image.Format, row, image.Row(0));
            for (var y = 1; y < image.Height; y++)
                image.Row(0).CopyTo(image.Row(y));
        }
        finally
        {
            System.Buffers.ArrayPool<float>.Shared.Return(floats);
        }
    }

    private static void RequireCanvas(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
    }

    private static bool AllFinite(ReadOnlySpan<double> values)
    {
        foreach (var value in values)
        {
            if (!double.IsFinite(value))
                return false;
        }

        return true;
    }

    private static double Min(ReadOnlySpan<double> values)
    {
        var m = values[0];
        foreach (var v in values)
            m = Math.Min(m, v);
        return m;
    }

    private static double Max(ReadOnlySpan<double> values)
    {
        var m = values[0];
        foreach (var v in values)
            m = Math.Max(m, v);
        return m;
    }

    // The inverse of a 3 × 3 matrix by its adjugate; false when it is singular.
    private static bool Invert(ReadOnlySpan<double> m, Span<double> inverse)
    {
        var a = m[4] * m[8] - m[5] * m[7];
        var b = m[5] * m[6] - m[3] * m[8];
        var c = m[3] * m[7] - m[4] * m[6];
        var determinant = m[0] * a + m[1] * b + m[2] * c;
        if (Math.Abs(determinant) < 1e-12 || !double.IsFinite(determinant))
            return false;
        var d = 1.0 / determinant;
        inverse[0] = a * d;
        inverse[1] = (m[2] * m[7] - m[1] * m[8]) * d;
        inverse[2] = (m[1] * m[5] - m[2] * m[4]) * d;
        inverse[3] = b * d;
        inverse[4] = (m[0] * m[8] - m[2] * m[6]) * d;
        inverse[5] = (m[2] * m[3] - m[0] * m[5]) * d;
        inverse[6] = c * d;
        inverse[7] = (m[1] * m[6] - m[0] * m[7]) * d;
        inverse[8] = (m[0] * m[4] - m[1] * m[3]) * d;
        return true;
    }
}
