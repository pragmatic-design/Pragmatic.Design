namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     Gamma, levels, curves and threshold: adjustments that are a function of each value alone. On 8-bit pixels the function
///     is computed once into a 256-entry table; on every other format it is evaluated on the value widened to a float, so a
///     16-bit or float image keeps its depth. Colour is changed, alpha kept.
/// </summary>
/// <remarks>
///     Values are taken on a 0..1 scale (an 8-bit value over 255), as stored: these act on sRGB values, as the levels and
///     curves of an editor do. A result is rounded half up and clamped, as narrowing rounds everywhere else.
/// </remarks>
public static class PointAdjustments
{
    /// <summary>Gamma correction: each value <c>v</c> becomes <c>v^(1/gamma)</c>. Above 1 brightens the mid-tones.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The gamma is not a positive, finite number.</exception>
    public static void Gamma(PixelBuffer image, float gamma)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (!float.IsFinite(gamma) || gamma <= 0f)
            throw new ArgumentOutOfRangeException(nameof(gamma), gamma, "Must be a positive, finite number.");
        var exponent = 1.0 / gamma;
        Apply(image, v => Math.Pow(v, exponent));
    }

    /// <summary>
    ///     Levels: <paramref name="inputBlack" /> and below become <paramref name="outputBlack" />, <paramref name="inputWhite" />
    ///     and above <paramref name="outputWhite" />, and the range between is stretched, through <paramref name="gamma" /> as
    ///     <see cref="Gamma" /> applies it. Values are on the 8-bit scale whatever the format.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The input black is not below the input white, or the gamma is not a positive, finite number.
    /// </exception>
    public static void Levels(PixelBuffer image, byte inputBlack, byte inputWhite, float gamma = 1f, byte outputBlack = 0, byte outputWhite = 255)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (inputBlack >= inputWhite)
            throw new ArgumentOutOfRangeException(nameof(inputBlack), inputBlack, "The input black must be below the input white.");
        if (!float.IsFinite(gamma) || gamma <= 0f)
            throw new ArgumentOutOfRangeException(nameof(gamma), gamma, "Must be a positive, finite number.");
        double low = inputBlack / 255.0, span = (inputWhite - inputBlack) / 255.0, exponent = 1.0 / gamma;
        double outLow = outputBlack / 255.0, outSpan = (outputWhite - outputBlack) / 255.0;
        Apply(image, v => outLow + Math.Pow(Math.Clamp((v - low) / span, 0.0, 1.0), exponent) * outSpan);
    }

    /// <summary>
    ///     A tone curve through <paramref name="points" /> (input, output, on the 8-bit scale), interpolated by a monotone
    ///     piecewise cubic (PCHIP, as SciPy's <c>PchipInterpolator</c>): it passes through every point and never overshoots
    ///     between them. Before the first point the curve holds the first output, after the last the last.
    /// </summary>
    /// <exception cref="ArgumentException">Fewer than two points, or inputs not strictly increasing.</exception>
    public static void Curves(PixelBuffer image, ReadOnlySpan<(byte Input, byte Output)> points)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (points.Length < 2)
            throw new ArgumentException("A curve needs at least two points.", nameof(points));
        var x = new double[points.Length];
        var y = new double[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            x[i] = points[i].Input / 255.0;
            y[i] = points[i].Output / 255.0;
            if (i > 0 && x[i] <= x[i - 1])
                throw new ArgumentException("The inputs must be strictly increasing.", nameof(points));
        }

        var curve = new MonotoneCubic(x, y);
        Apply(image, curve.Evaluate);
    }

    /// <summary>
    ///     Black and white by luma: a pixel whose luma is at or above <paramref name="level" /> becomes white, any other
    ///     black; alpha is kept. The luma is Rec. 709's, <c>(2126 R + 7152 G + 722 B) / 10000</c> on the 8-bit scale, rounded
    ///     half up, in integers, so the boundary is exact.
    /// </summary>
    public static void Threshold(PixelBuffer image, byte level)
    {
        ArgumentNullException.ThrowIfNull(image);
        var scale = PixelRows.Scale(image.Format);
        var floats = System.Buffers.ArrayPool<float>.Shared.Rent(image.Width * 4);
        try
        {
            var row = floats.AsSpan(0, image.Width * 4);
            for (var y = 0; y < image.Height; y++)
            {
                if (image.Format == PixelFormat.Rgba8)
                {
                    ThresholdRow8(image.Row(y), level);
                    continue;
                }

                PixelRows.Widen(image.Format, image.Row(y), row);
                for (var x = 0; x < row.Length; x += 4)
                {
                    // A deeper format is brought to the 8-bit scale and rounded as the 8-bit path rounds, so a level means
                    // the same on any format.
                    var luma = (2126.0 * row[x] + 7152.0 * row[x + 1] + 722.0 * row[x + 2]) / 10000.0 / scale * 255.0;
                    row[x] = row[x + 1] = row[x + 2] = Math.Floor(luma + 0.5) >= level ? scale : 0f;
                }

                PixelRows.Narrow(image.Format, row, image.Row(y));
            }
        }
        finally
        {
            System.Buffers.ArrayPool<float>.Shared.Return(floats);
        }
    }

    private static void ThresholdRow8(Span<byte> row, byte level)
    {
        for (var x = 0; x < row.Length; x += 4)
        {
            var luma = (2126 * row[x] + 7152 * row[x + 1] + 722 * row[x + 2] + 5000) / 10000;
            var value = luma >= level ? (byte)255 : (byte)0;
            row[x] = row[x + 1] = row[x + 2] = value;
        }
    }

    // The function on the 0..1 scale: a table for 8-bit pixels, evaluated per value on any other format.
    private static void Apply(PixelBuffer image, Func<double, double> function)
    {
        if (image.Format == PixelFormat.Rgba8)
        {
            Span<byte> table = stackalloc byte[256];
            for (var c = 0; c < 256; c++)
                table[c] = (byte)Math.Clamp(Math.Floor(function(c / 255.0) * 255.0 + 0.5), 0.0, 255.0);
            var pixels = image.Pixels;
            for (var i = 0; i < pixels.Length; i += 4)
            {
                pixels[i] = table[pixels[i]];
                pixels[i + 1] = table[pixels[i + 1]];
                pixels[i + 2] = table[pixels[i + 2]];
            }

            return;
        }

        var scale = PixelRows.Scale(image.Format);
        var floats = System.Buffers.ArrayPool<float>.Shared.Rent(image.Width * 4);
        try
        {
            var row = floats.AsSpan(0, image.Width * 4);
            for (var y = 0; y < image.Height; y++)
            {
                PixelRows.Widen(image.Format, image.Row(y), row);
                for (var x = 0; x < row.Length; x += 4)
                {
                    for (var c = 0; c < 3; c++)
                        row[x + c] = (float)(function(Math.Clamp(row[x + c] / scale, 0f, 1f)) * scale);
                }

                PixelRows.Narrow(image.Format, row, image.Row(y));
            }
        }
        finally
        {
            System.Buffers.ArrayPool<float>.Shared.Return(floats);
        }
    }
}
