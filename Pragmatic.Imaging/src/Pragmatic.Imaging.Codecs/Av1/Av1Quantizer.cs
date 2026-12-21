namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The quantizer steps of a <c>qindex</c>, the rounding that turns transform coefficients into levels, and the
///     decoder's way back: a level times its step, halved for a 32×32 transform (the specification's <c>dqDenom</c>), with
///     no quantizer matrix.
/// </summary>
internal static partial class Av1Quantizer
{
    public static int DcStep(int qIndex) => DcLookup[qIndex];

    public static int AcStep(int qIndex) => AcLookup[qIndex];

    /// <summary>
    ///     The level of <paramref name="coefficient" /> at <paramref name="step" />: its magnitude over the step, rounded down
    ///     unless the remainder passes <paramref name="rounding" />, so that values just past a step's half fall to zero,
    ///     which costs fewer bits than it loses in quality.
    /// </summary>
    public static int Quantize(double coefficient, int step, double rounding)
    {
        var level = (int)((Math.Abs(coefficient) / step) + rounding);
        return coefficient < 0 ? -level : level;
    }

    /// <summary>The coefficient a decoder rebuilds from <paramref name="level" /> in an <paramref name="n" />-square transform.</summary>
    public static int Dequantize(int level, int step, int n)
    {
        var magnitude = (Math.Abs(level) * step) >> (n == 32 ? 1 : 0);
        return level < 0 ? -magnitude : magnitude;
    }
}
