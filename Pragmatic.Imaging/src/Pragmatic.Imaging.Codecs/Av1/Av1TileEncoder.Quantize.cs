// Follows rav1e (BSD-2-Clause, Copyright (c) 2017-2023 the rav1e contributors): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1;

internal sealed partial class Av1TileEncoder
{
    // The rounding of a coefficient's remainder, in 256ths of a step, as rav1e's quantizer shapes it: the DC on its own;
    // past the last coefficient that reaches 1 - RoundEob steps, everything zero; before it, in scan order, the tail of
    // zeros and ones rounded down harder than a run of larger levels, whose bits go to magnitude rather than position.
    // rav1e's values are 109, 98, 109 and 88; these code the reference photographs smaller at the native encoder's SSIM.
    private const double RoundDc = 100 / 256.0;
    private const double RoundTail = 90 / 256.0;
    private const double RoundLarge = 100 / 256.0;
    private const double RoundEob = 80 / 256.0;

    // The levels of an n-square transform's coefficients at the block's steps, and what the decoder dequantizes them to.
    // Returns whether any level is not zero.
    private bool Quantize(ReadOnlySpan<double> coefficients, int n, Span<int> levels, Span<int> dequantized)
    {
        // The decoder halves a 32×32 transform's dequantized coefficients, so its levels count half steps.
        var scale = n == 32 ? 2.0 : 1.0;
        var scan = Av1Scans.For(n);
        var area = n * n;
        levels[..area].Clear();
        dequantized[..area].Clear();
        var dc = Av1Quantizer.Quantize(coefficients[0] * scale, _dcStep, RoundDc);
        levels[0] = dc;
        dequantized[0] = Av1Quantizer.Dequantize(dc, _dcStep, n);
        var any = dc != 0;

        var deadzone = _acStep * (1 - RoundEob);
        var end = 0;
        for (var c = area - 1; c > 0; c--)
        {
            if (Math.Abs(coefficients[scan[c]] * scale) >= deadzone)
            {
                end = c + 1;
                break;
            }
        }

        var large = true;
        for (var c = 1; c < end; c++)
        {
            var at = scan[c];
            var steps = Math.Abs(coefficients[at] * scale) / _acStep;
            var rounding = (int)steps > (large ? 0 : 1) ? RoundLarge : RoundTail;
            var level = (int)(steps + rounding);
            if (large && level == 0)
                large = false;
            else if (level > 1)
                large = true;
            if (level == 0)
                continue;
            var signed = coefficients[at] < 0 ? -level : level;
            levels[at] = signed;
            dequantized[at] = Av1Quantizer.Dequantize(signed, _acStep, n);
            any = true;
        }

        return any;
    }
}
