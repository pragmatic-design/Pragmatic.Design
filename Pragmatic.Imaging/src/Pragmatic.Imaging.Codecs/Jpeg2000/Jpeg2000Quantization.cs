namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The quantization of one component, from QCD or QCC (T.800 A.6.4, A.6.5): the style (none, scalar derived or scalar
///     expounded), the guard bits, and an exponent and mantissa per subband, in the order the marker lists them: LL, then
///     HL, LH and HH of each level from the lowest resolution up. A derived quantization lists the LL's alone.
/// </summary>
internal sealed record Jpeg2000Quantization(int Style, int GuardBits, int[] Exponents, int[] Mantissas)
{
    public const int None = 0;
    public const int ScalarDerived = 1;
    public const int ScalarExpounded = 2;

    /// <summary>
    ///     The exponent and mantissa of the subband at <paramref name="bandIndex" /> in marker order, which lies
    ///     <paramref name="decompositions" /> decompositions from the image, in a component of <paramref name="levels" />
    ///     levels (Equation E-5 for a derived quantization).
    /// </summary>
    public (int Exponent, int Mantissa) For(int bandIndex, int decompositions, int levels)
    {
        if (Style == ScalarDerived)
            return (Exponents[0] - levels + decompositions, Mantissas[0]);
        if (bandIndex >= Exponents.Length)
            throw new ImageDecodeException($"JPEG 2000: the quantization lists {Exponents.Length} subbands, and subband {bandIndex} is coded.");
        return (Exponents[bandIndex], Mantissas[bandIndex]);
    }
}
