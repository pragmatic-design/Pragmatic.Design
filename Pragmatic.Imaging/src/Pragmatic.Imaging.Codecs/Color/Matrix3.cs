namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>3 × 3 matrices as nine doubles, row-major: what the colour conversions compose, in double precision.</summary>
internal static class Matrix3
{
    public static double[] Multiply(double[] a, double[] b)
    {
        var result = new double[9];
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 3; column++)
                result[row * 3 + column] = a[row * 3] * b[column] + a[row * 3 + 1] * b[3 + column] + a[row * 3 + 2] * b[6 + column];
        }

        return result;
    }

    public static double[] Invert(double[] m)
    {
        var determinant = m[0] * (m[4] * m[8] - m[5] * m[7]) - m[1] * (m[3] * m[8] - m[5] * m[6]) + m[2] * (m[3] * m[7] - m[4] * m[6]);
        if (Math.Abs(determinant) < 1e-12)
            throw new ImageDecodeException("A colour matrix has no inverse: its colorants are not independent.");
        var inverse = 1.0 / determinant;
        return
        [
            (m[4] * m[8] - m[5] * m[7]) * inverse, (m[2] * m[7] - m[1] * m[8]) * inverse, (m[1] * m[5] - m[2] * m[4]) * inverse,
            (m[5] * m[6] - m[3] * m[8]) * inverse, (m[0] * m[8] - m[2] * m[6]) * inverse, (m[2] * m[3] - m[0] * m[5]) * inverse,
            (m[3] * m[7] - m[4] * m[6]) * inverse, (m[1] * m[6] - m[0] * m[7]) * inverse, (m[0] * m[4] - m[1] * m[3]) * inverse,
        ];
    }

    public static double[] Times(double[] m, double x, double y, double z) =>
        [m[0] * x + m[1] * y + m[2] * z, m[3] * x + m[4] * y + m[5] * z, m[6] * x + m[7] * y + m[8] * z];

    public static double[] Diagonal(double a, double b, double c) => [a, 0, 0, 0, b, 0, 0, 0, c];
}
