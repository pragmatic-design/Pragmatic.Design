namespace Pragmatic.Pdf.Rendering.Functions;

/// <summary>
///     Several one-output functions read as one (ISO 32000-1 §8.7.4.5.1, the array form shadings and soft-mask transfer
///     functions allow): the same inputs to each, output i from function i.
/// </summary>
internal sealed class FunctionArray(float[] domain, PdfFunction[] functions) : PdfFunction(domain, null, functions.Length)
{
    protected override void Compute(ReadOnlySpan<float> input, Span<float> output)
    {
        Span<float> one = stackalloc float[MaxArity];
        for (var o = 0; o < functions.Length; o++)
        {
            functions[o].Evaluate(input, one);
            output[o] = one[0];
        }
    }
}
