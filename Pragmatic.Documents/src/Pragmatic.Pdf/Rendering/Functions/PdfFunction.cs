namespace Pragmatic.Pdf.Rendering.Functions;

/// <summary>
///     A function of ISO 32000-1 §7.10: m numbers in, n numbers out. Each input is clipped to the function's domain before it
///     is used and each output to its range, when it has one, after; what the function does in between is its type's.
/// </summary>
internal abstract class PdfFunction
{
    /// <summary>The most inputs or outputs a function may have here; more is a malformed file.</summary>
    public const int MaxArity = 32;

    private readonly float[] _domain;
    private readonly float[]? _range;

    protected PdfFunction(float[] domain, float[]? range, int outputs)
    {
        _domain = domain;
        _range = range;
        Outputs = outputs;
    }

    /// <summary>Numbers the function takes.</summary>
    public int Inputs => _domain.Length / 2;

    /// <summary>Numbers the function gives.</summary>
    public int Outputs { get; }

    /// <summary>
    ///     The function at <paramref name="input" />, into the first <see cref="Outputs" /> numbers of <paramref name="output" />.
    ///     Inputs it lacks count as the low end of their domain; a non-finite one does too.
    /// </summary>
    public void Evaluate(ReadOnlySpan<float> input, Span<float> output)
    {
        Span<float> clipped = stackalloc float[Inputs];
        for (var i = 0; i < clipped.Length; i++)
        {
            var low = _domain[2 * i];
            var value = i < input.Length && float.IsFinite(input[i]) ? input[i] : low;
            clipped[i] = Math.Clamp(value, low, Math.Max(low, _domain[2 * i + 1]));
        }

        var outputs = output[..Outputs];
        outputs.Clear();
        Compute(clipped, outputs);
        for (var o = 0; o < outputs.Length; o++)
        {
            if (!float.IsFinite(outputs[o]))
                outputs[o] = 0f;
            if (_range is not null && 2 * o + 1 < _range.Length)
                outputs[o] = Math.Clamp(outputs[o], _range[2 * o], Math.Max(_range[2 * o], _range[2 * o + 1]));
        }
    }

    /// <summary>The low and high end of input <paramref name="i" />'s domain.</summary>
    public (float Low, float High) Domain(int i) => (_domain[2 * i], _domain[2 * i + 1]);

    /// <summary>The range of output <paramref name="o" />, or null when the function states none.</summary>
    protected (float Low, float High)? Range(int o) => _range is not null && 2 * o + 1 < _range.Length ? (_range[2 * o], _range[2 * o + 1]) : null;

    /// <summary>The function's own work, on inputs already within its domain; outputs are clipped after.</summary>
    protected abstract void Compute(ReadOnlySpan<float> input, Span<float> output);
}
