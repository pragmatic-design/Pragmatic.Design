namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     A monotone piecewise cubic Hermite interpolant (PCHIP) through points with strictly increasing x, built as SciPy's
///     <c>PchipInterpolator</c> builds it: the slope at an interior point is the weighted harmonic mean of the secants
///     beside it, or zero where they change sign; at an end, a three-point estimate kept from overshooting. Two points give
///     a straight line. Outside the points the curve holds its end values.
/// </summary>
internal sealed class MonotoneCubic
{
    private readonly double[] _x;
    private readonly double[] _y;
    private readonly double[] _slopes;

    public MonotoneCubic(double[] x, double[] y)
    {
        _x = x;
        _y = y;
        _slopes = Slopes(x, y);
    }

    public double Evaluate(double value)
    {
        if (value <= _x[0])
            return _y[0];
        if (value >= _x[^1])
            return _y[^1];
        var k = Array.BinarySearch(_x, value);
        if (k >= 0)
            return _y[k];
        k = ~k - 1;
        var h = _x[k + 1] - _x[k];
        var t = (value - _x[k]) / h;
        var t2 = t * t;
        var t3 = t2 * t;
        return (2 * t3 - 3 * t2 + 1) * _y[k] + (t3 - 2 * t2 + t) * h * _slopes[k]
               + (-2 * t3 + 3 * t2) * _y[k + 1] + (t3 - t2) * h * _slopes[k + 1];
    }

    private static double[] Slopes(double[] x, double[] y)
    {
        var n = x.Length;
        var h = new double[n - 1];
        var m = new double[n - 1];
        for (var k = 0; k < n - 1; k++)
        {
            h[k] = x[k + 1] - x[k];
            m[k] = (y[k + 1] - y[k]) / h[k];
        }

        var d = new double[n];
        if (n == 2)
        {
            d[0] = d[1] = m[0];
            return d;
        }

        for (var k = 1; k < n - 1; k++)
        {
            if (Math.Sign(m[k - 1]) != Math.Sign(m[k]) || m[k - 1] == 0 || m[k] == 0)
                continue;
            var w1 = 2 * h[k] + h[k - 1];
            var w2 = h[k] + 2 * h[k - 1];
            d[k] = (w1 + w2) / (w1 / m[k - 1] + w2 / m[k]);
        }

        d[0] = Edge(h[0], h[1], m[0], m[1]);
        d[n - 1] = Edge(h[n - 2], h[n - 3], m[n - 2], m[n - 3]);
        return d;
    }

    // SciPy's one-sided three-point estimate, kept from overshooting.
    private static double Edge(double h0, double h1, double m0, double m1)
    {
        var d = ((2 * h0 + h1) * m0 - h0 * m1) / (h0 + h1);
        if (Math.Sign(d) != Math.Sign(m0))
            return 0;
        if (Math.Sign(m0) != Math.Sign(m1) && Math.Abs(d) > Math.Abs(3 * m0))
            return 3 * m0;
        return d;
    }
}
