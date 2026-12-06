namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     A colour lookup table of three or four inputs: the outputs at a grid of points on each input axis, the first input
///     varying slowest as ICC stores them. A device-to-connection-space table has three outputs; three inputs are read
///     between the points by tetrahedral interpolation, four as LittleCMS reads them (<c>Eval4Inputs</c>), tetrahedrally on
///     the last three at the two grid points around the first input, then linearly between the two. A connection-space-to-
///     device table (a <c>B2A</c>) has three inputs and as many outputs as the device has channels, read by
///     <see cref="Evaluate(ReadOnlySpan{float}, Span{float}, bool)" />.
/// </summary>
internal sealed class IccLutTable
{
    private readonly int _points0;
    private readonly int _points1;
    private readonly int _points2;
    private readonly int _points3;
    private readonly float[] _values;

    /// <param name="points">The grid points on each of the three or four axes, each at least 2.</param>
    /// <param name="values">The outputs, 0 to 1, for every point, the first axis slowest.</param>
    /// <param name="outputs">How many outputs each point holds: 3 unless the table is a <c>B2A</c>'s.</param>
    public IccLutTable(ReadOnlySpan<int> points, float[] values, int outputs = 3)
    {
        if (points.Length is not (3 or 4))
            throw new ImageDecodeException($"An ICC colour lookup table of {points.Length} inputs is not one of three or four.");
        if (outputs is < 1 or > 15)
            throw new ImageDecodeException($"An ICC colour lookup table of {outputs} outputs is not one of 1 to 15.");
        var count = outputs;
        foreach (var p in points)
        {
            if (p < 2)
                throw new ImageDecodeException("An ICC colour lookup table needs at least two grid points on each of its axes.");
            count *= p;
        }

        if (values.Length != count)
            throw new ImageDecodeException("An ICC colour lookup table holds a number of values its grid does not give.");
        Inputs = points.Length;
        Outputs = outputs;
        (_points0, _points1, _points2) = (points[0], points[1], points[2]);
        _points3 = Inputs == 4 ? points[3] : 1;
        _values = values;
    }

    /// <summary>The number of inputs: 3, or 4 for a CMYK table.</summary>
    public int Inputs { get; }

    /// <summary>The number of outputs: 3, or the device's channels for a <c>B2A</c>'s table.</summary>
    public int Outputs { get; }

    /// <summary>
    ///     Every output at the three inputs, each clamped to 0 to 1, for a table of any number of outputs: trilinearly when
    ///     <paramref name="trilinear" />, as LittleCMS reads a <c>B2A</c> of a Lab connection space
    ///     (<c>ChangeInterpolationToTrilinear</c>), tetrahedrally otherwise.
    /// </summary>
    public void Evaluate(ReadOnlySpan<float> input, Span<float> output, bool trilinear)
    {
        var (i, fx) = Cell(input[0], _points0);
        var (j, fy) = Cell(input[1], _points1);
        var (k, fz) = Cell(input[2], _points2);
        var sz = Outputs;
        var sy = _points2 * sz;
        var sx = _points1 * sy;
        var c000 = i * sx + j * sy + k * sz;
        if (!trilinear)
        {
            Tetrahedral(c000, sx, sy, sz, fx, fy, fz, output, Outputs);
            return;
        }

        for (var o = 0; o < Outputs; o++)
        {
            var b = c000 + o;
            var x00 = Lerp(fx, _values[b], _values[b + sx]);
            var x01 = Lerp(fx, _values[b + sz], _values[b + sx + sz]);
            var x10 = Lerp(fx, _values[b + sy], _values[b + sx + sy]);
            var x11 = Lerp(fx, _values[b + sy + sz], _values[b + sx + sy + sz]);
            output[o] = Lerp(fz, Lerp(fy, x00, x10), Lerp(fy, x01, x11));
        }
    }

    private static float Lerp(float a, float low, float high) => low + (high - low) * a;

    /// <summary>The three outputs at <paramref name="x" />, <paramref name="y" />, <paramref name="z" />, each clamped to 0 to 1.</summary>
    public void Evaluate(float x, float y, float z, Span<float> output)
    {
        var (i, fx) = Cell(x, _points0);
        var (j, fy) = Cell(y, _points1);
        var (k, fz) = Cell(z, _points2);
        Tetrahedral((i * _points1 * _points2 + j * _points2 + k) * 3, _points1 * _points2 * 3, _points2 * 3, 3, fx, fy, fz, output, 3);
    }

    /// <summary>The three outputs at the four inputs <paramref name="w" />, <paramref name="x" />, <paramref name="y" />, <paramref name="z" />.</summary>
    public void Evaluate(float w, float x, float y, float z, Span<float> output)
    {
        var (h, fw) = Cell(w, _points0);
        var (i, fx) = Cell(x, _points1);
        var (j, fy) = Cell(y, _points2);
        var (k, fz) = Cell(z, _points3);
        var sw = _points1 * _points2 * _points3 * 3;
        var (sx, sy) = (_points2 * _points3 * 3, _points3 * 3);
        var at = h * sw + (i * _points2 * _points3 + j * _points3 + k) * 3;

        Span<float> upper = stackalloc float[3];
        Tetrahedral(at, sx, sy, 3, fx, fy, fz, output, 3);
        Tetrahedral(at + sw, sx, sy, 3, fx, fy, fz, upper, 3);
        for (var o = 0; o < 3; o++)
            output[o] += fw * (upper[o] - output[o]);
    }

    // The tetrahedral interpolation of `outputs` values in the cube whose first corner is at `c000`, the axes `sx`, `sy`, `sz`
    // values apart. Inlined so that the three-input path, which an RGB table's every pixel takes, costs what it did before four
    // inputs shared it: its callers pass a constant 3.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Tetrahedral(int c000, int sx, int sy, int sz, float fx, float fy, float fz, Span<float> output, int outputs)
    {
        for (var o = 0; o < outputs; o++)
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
