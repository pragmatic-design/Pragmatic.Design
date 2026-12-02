namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>
///     The inverse DCT of a 12-bit block (ITU T.81, A.3.3), in double precision: the samples it gives, level-shifted by 2048 and
///     clamped to 0 to 4095, then brought to 8 bits by rounding v × 255 / 4095. At a reduced decode scale the block becomes the
///     averages of its 12-bit samples over squares of 2, 4 or 8, rounded the same way. A 12-bit file is rare enough that a
///     transform as plain as the definition is the right one: it is exact where a fixed-point one would need wider products.
/// </summary>
internal static class JpegIdct12
{
    private const int Center = 2048;
    private const int Maximum = 4095;

    // Basis[x * 8 + u] = C(u) / 2 × cos((2x + 1) u π / 16), C(0) = 1 / √2 and C(u) = 1 otherwise: the transform is separable.
    private static readonly double[] Basis = BuildBasis();

    /// <param name="coefficients">The 64 dequantised coefficients, natural order.</param>
    /// <param name="size">Samples a side of the block becomes: 8, 4, 2 or 1.</param>
    /// <param name="plane">Where the block's top-left sample goes.</param>
    /// <param name="stride">The plane's row stride.</param>
    public static void Transform(ReadOnlySpan<int> coefficients, int size, Span<byte> plane, int stride)
    {
        Span<double> rows = stackalloc double[64];
        Span<int> samples = stackalloc int[64];
        for (var v = 0; v < 8; v++)
        {
            for (var x = 0; x < 8; x++)
            {
                var sum = 0.0;
                for (var u = 0; u < 8; u++)
                    sum += Basis[x * 8 + u] * coefficients[v * 8 + u];
                rows[v * 8 + x] = sum;
            }
        }

        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                var sum = 0.0;
                for (var v = 0; v < 8; v++)
                    sum += Basis[y * 8 + v] * rows[v * 8 + x];
                samples[y * 8 + x] = Math.Clamp((int)Math.Round(sum, MidpointRounding.AwayFromZero) + Center, 0, Maximum);
            }
        }

        var box = 8 / size;
        var area = box * box;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var total = 0;
                for (var dy = 0; dy < box; dy++)
                {
                    for (var dx = 0; dx < box; dx++)
                        total += samples[(y * box + dy) * 8 + x * box + dx];
                }

                // The average and the change of scale in one rounding: total / area × 255 / 4095.
                plane[y * stride + x] = (byte)((total * 255L + area * Maximum / 2) / (area * Maximum));
            }
        }
    }

    private static double[] BuildBasis()
    {
        var basis = new double[64];
        for (var x = 0; x < 8; x++)
        {
            for (var u = 0; u < 8; u++)
                basis[x * 8 + u] = (u == 0 ? 1 / Math.Sqrt(2) : 1) / 2 * Math.Cos((2 * x + 1) * u * Math.PI / 16);
        }

        return basis;
    }
}
