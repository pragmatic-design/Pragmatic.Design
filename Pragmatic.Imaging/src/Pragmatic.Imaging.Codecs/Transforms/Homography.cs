namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     The projective transform that sends four points to four others: the 3 × 3 matrix, its last entry 1, whose eight
///     unknowns the eight equations of the four pairs fix, solved by Gaussian elimination with partial pivoting.
/// </summary>
internal static class Homography
{
    /// <summary>Writes the row-major matrix into <paramref name="matrix" />; false when the points make no unique transform.</summary>
    public static bool Solve(ReadOnlySpan<(double X, double Y)> from, ReadOnlySpan<(double X, double Y)> to, Span<double> matrix)
    {
        // Each pair (x, y) → (u, v) gives
        //   h0 x + h1 y + h2 − h6 x u − h7 y u = u
        //   h3 x + h4 y + h5 − h6 x v − h7 y v = v
        Span<double> a = stackalloc double[8 * 9];
        for (var i = 0; i < 4; i++)
        {
            var (x, y) = from[i];
            var (u, v) = to[i];
            if (!double.IsFinite(u) || !double.IsFinite(v))
                return false;
            Set(a, 2 * i, [x, y, 1, 0, 0, 0, -x * u, -y * u, u]);
            Set(a, 2 * i + 1, [0, 0, 0, x, y, 1, -x * v, -y * v, v]);
        }

        for (var column = 0; column < 8; column++)
        {
            var pivot = column;
            for (var row = column + 1; row < 8; row++)
            {
                if (Math.Abs(a[row * 9 + column]) > Math.Abs(a[pivot * 9 + column]))
                    pivot = row;
            }

            if (Math.Abs(a[pivot * 9 + column]) < 1e-12)
                return false;
            if (pivot != column)
            {
                for (var k = 0; k < 9; k++)
                    (a[column * 9 + k], a[pivot * 9 + k]) = (a[pivot * 9 + k], a[column * 9 + k]);
            }

            for (var row = 0; row < 8; row++)
            {
                if (row == column)
                    continue;
                var factor = a[row * 9 + column] / a[column * 9 + column];
                for (var k = column; k < 9; k++)
                    a[row * 9 + k] -= factor * a[column * 9 + k];
            }
        }

        for (var i = 0; i < 8; i++)
            matrix[i] = a[i * 9 + 8] / a[i * 9 + i];
        matrix[8] = 1;
        return true;
    }

    private static void Set(Span<double> a, int row, ReadOnlySpan<double> values) => values.CopyTo(a.Slice(row * 9, 9));
}
