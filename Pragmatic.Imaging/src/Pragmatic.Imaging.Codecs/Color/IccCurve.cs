namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     A tone curve of an ICC profile, from a device value to a linear one, both 0 to 1: the identity, a pure gamma, a
///     table sampled at equal steps and read with linear interpolation (<c>curv</c>), or one of the five parametric
///     functions of ICC.1 (<c>para</c>).
/// </summary>
public sealed class IccCurve
{
    private readonly float[] _table;
    private readonly float[] _parameters;
    private readonly int _function;

    private IccCurve(float[] table, float[] parameters, int function)
    {
        _table = table;
        _parameters = parameters;
        _function = function;
    }

    public static IccCurve Identity { get; } = new([], [1f], 0);

    /// <summary>Whether the curve is a sampled table, which LittleCMS evaluates on 16-bit words.</summary>
    internal bool IsSampled => _function < 0;

    public static IccCurve Gamma(float gamma) => new([], [gamma], 0);

    /// <summary>A sampled curve: <paramref name="samples" /> at equal steps from 0 to 1, each 0 to 1.</summary>
    public static IccCurve Table(float[] samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        return samples.Length switch
        {
            0 => Identity,
            1 => throw new ArgumentException("A table of one sample is a gamma, not a table.", nameof(samples)),
            _ => new IccCurve(samples, [], -1),
        };
    }

    /// <summary>
    ///     ICC's parametric function <paramref name="function" />, 0 to 4, with its parameters in the order the
    ///     specification gives them: g, a, b, c, d, e, f.
    /// </summary>
    public static IccCurve Parametric(int function, float[] parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        int[] counts = [1, 3, 4, 5, 7];
        if (function is < 0 or > 4)
            throw new ArgumentOutOfRangeException(nameof(function), function, "ICC defines parametric functions 0 to 4.");
        if (parameters.Length != counts[function])
            throw new ArgumentException($"Function {function} takes {counts[function]} parameters, not {parameters.Length}.", nameof(parameters));
        return new IccCurve([], parameters, function);
    }

    /// <summary>The linear value of device value <paramref name="x" />, both 0 to 1; out of range in is clamped.</summary>
    public float Evaluate(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        if (_function < 0)
        {
            var position = x * (_table.Length - 1);
            var index = Math.Min((int)position, _table.Length - 2);
            var fraction = position - index;
            return _table[index] + (_table[index + 1] - _table[index]) * fraction;
        }

        var p = _parameters;
        return _function switch
        {
            0 => MathF.Pow(x, p[0]),
            // Y = (aX + b)^g for X >= -b/a, else 0
            1 => x >= -p[2] / p[1] ? MathF.Pow(Math.Max(p[1] * x + p[2], 0f), p[0]) : 0f,
            // Y = (aX + b)^g + c for X >= -b/a, else c
            2 => x >= -p[2] / p[1] ? MathF.Pow(Math.Max(p[1] * x + p[2], 0f), p[0]) + p[3] : p[3],
            // Y = (aX + b)^g for X >= d, else cX
            3 => x >= p[4] ? MathF.Pow(Math.Max(p[1] * x + p[2], 0f), p[0]) : p[3] * x,
            // Y = (aX + b)^g + e for X >= d, else cX + f
            _ => x >= p[4] ? MathF.Pow(Math.Max(p[1] * x + p[2], 0f), p[0]) + p[5] : p[3] * x + p[6],
        };
    }
}
