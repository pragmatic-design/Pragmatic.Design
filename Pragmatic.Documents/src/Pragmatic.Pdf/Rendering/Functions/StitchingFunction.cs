namespace Pragmatic.Pdf.Rendering.Functions;

/// <summary>
///     A stitching function (ISO 32000-1 §7.10.4, type 3): one input, its domain cut at the bounds into k pieces, each piece
///     mapped through its pair of the encode array onto the domain of its own function.
/// </summary>
internal sealed class StitchingFunction(float[] domain, float[]? range, PdfFunction[] functions, float[] bounds, float[] encode)
    : PdfFunction(domain, range, functions[0].Outputs)
{
    protected override void Compute(ReadOnlySpan<float> input, Span<float> output)
    {
        var x = input[0];
        var (low, high) = Domain(0);
        // The piece is the first whose upper bound lies above x; x on a bound belongs to the piece after it (§7.10.4), and
        // the domain's high end belongs to the last piece.
        var piece = 0;
        while (piece < bounds.Length && x >= bounds[piece])
            piece++;
        var from = piece == 0 ? low : bounds[piece - 1];
        var to = piece == bounds.Length ? high : bounds[piece];
        var (e0, e1) = (encode[2 * piece], encode[2 * piece + 1]);
        var mapped = to > from ? e0 + (x - from) * (e1 - e0) / (to - from) : e0;
        Span<float> one = [mapped];
        functions[piece].Evaluate(one, output);
    }
}
