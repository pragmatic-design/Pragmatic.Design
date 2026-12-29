namespace Pragmatic.Pdf.Rendering.Functions;

/// <summary>An exponential interpolation function (ISO 32000-1 §7.10.3, type 2): <c>C0 + x^N × (C1 − C0)</c>, one input.</summary>
internal sealed class ExponentialFunction(float[] domain, float[]? range, float[] c0, float[] c1, float exponent)
    : PdfFunction(domain, range, c0.Length)
{
    protected override void Compute(ReadOnlySpan<float> input, Span<float> output)
    {
        var x = input[0];
        var power = exponent == 1f ? x : MathF.Pow(x, exponent);
        for (var o = 0; o < output.Length; o++)
            output[o] = c0[o] + power * (c1[o] - c0[o]);
    }
}
