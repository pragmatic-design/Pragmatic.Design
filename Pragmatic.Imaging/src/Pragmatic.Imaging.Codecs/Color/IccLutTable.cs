namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     A colour lookup table of three inputs and three outputs: the outputs at a grid of points on each input axis, the
///     first input varying slowest as ICC stores them, read between the points by tetrahedral interpolation, as LittleCMS
///     reads a three-input table.
/// </summary>
internal sealed class IccLutTable
{
    private readonly int _points0;
    private readonly int _points1;
    private readonly int _points2;
    private readonly float[] _values;

    /// <param name="points">The grid points on each of the three axes, each at least 2.</param>
    /// <param name="values">Three outputs, 0 to 1, for every point, the first axis slowest.</param>
    public IccLutTable(ReadOnlySpan<int> points, float[] values)
    {
        if (points.Length != 3 || points[0] < 2 || points[1] < 2 || points[2] < 2)
            throw new ImageDecodeException("An ICC colour lookup table needs at least two grid points on each of its three axes.");
        if (values.Length != points[0] * points[1] * points[2] * 3)
            throw new ImageDecodeException("An ICC colour lookup table holds a number of values its grid does not give.");
        (_points0, _points1, _points2) = (points[0], points[1], points[2]);
        _values = values;
    }

    /// <summary>The three outputs at <paramref name="x" />, <paramref name="y" />, <paramref name="z" />, each clamped to 0 to 1.</summary>
    public void Evaluate(float x, float y, float z, Span<float> output)
    {
        var (i, fx) = Cell(x, _points0);
        var (j, fy) = Cell(y, _points1);
        var (k, fz) = Cell(z, _points2);

        // The offsets of the eight corners of the cell, in values.
        var sx = _points1 * _points2 * 3;
        var sy = _points2 * 3;
        const int sz = 3;
        var c000 = (i * _points1 * _points2 + j * _points2 + k) * 3;

        for (var o = 0; o < 3; o++)
        {
            var b = c000 + o;
            float v000 = _values[b], v111 = _values[b + sx + sy + sz];
            float result;
            if (fx >= fy)
            {
                if (fy >= fz)
                    result = v000 + fx * (_values[b + sx] - v000) + fy * (_values[b + sx + sy] - _values[b + sx]) + fz * (v111 - _values[b + sx + sy]);
                else if (fx >= fz)
                    result = v000 + fx * (_values[b + sx] - v000) + fz * (_values[b + sx + sz] - _values[b + sx]) + fy * (v111 - _values[b + sx + sz]);
                else
                    result = v000 + fz * (_values[b + sz] - v000) + fx * (_values[b + sx + sz] - _values[b + sz]) + fy * (v111 - _values[b + sx + sz]);
            }
            else
            {
                if (fz >= fy)
                    result = v000 + fz * (_values[b + sz] - v000) + fy * (_values[b + sy + sz] - _values[b + sz]) + fx * (v111 - _values[b + sy + sz]);
                else if (fz >= fx)
                    result = v000 + fy * (_values[b + sy] - v000) + fz * (_values[b + sy + sz] - _values[b + sy]) + fx * (v111 - _values[b + sy + sz]);
                else
                    result = v000 + fy * (_values[b + sy] - v000) + fx * (_values[b + sx + sy] - _values[b + sy]) + fz * (v111 - _values[b + sx + sy]);
            }

            output[o] = result;
        }
    }

    // The cell's lower point on an axis of `points` points, and where in the cell the input falls, 0 to 1.
    private static (int Index, float Fraction) Cell(float value, int points)
    {
        var position = Math.Clamp(value, 0f, 1f) * (points - 1);
        var index = Math.Min((int)position, points - 2);
        return (index, position - index);
    }
}
