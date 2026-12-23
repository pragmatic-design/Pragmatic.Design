// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
using Pragmatic.Imaging.Codecs.Av1.Decoding;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The coefficients of a loop restoration unit as a tile codes them, the inverse of the decoder's
///     <c>read_wiener_filter</c> and <c>read_sgrproj_filter</c>: each value coded against the last one of its plane in the
///     tile, as libaom's <c>aom_write_primitive_refsubexpfin</c> codes it. Every method counts the bits it would write, so
///     the search prices a choice with the code that writes it.
/// </summary>
internal static class Av1RestorationCoder
{
    /// <summary>A unit restored by neither filter.</summary>
    public const int None = 0;

    /// <summary>A unit restored by the Wiener filter, <c>RESTORE_WIENER</c>.</summary>
    public const int Wiener = Av1RestorationPlane.Wiener;

    /// <summary>A unit restored by the self-guided filter, <c>RESTORE_SGRPROJ</c>.</summary>
    public const int SelfGuided = Av1RestorationPlane.SelfGuided;

    /// <summary>The values of each plane's Wiener reference: taps 0 to 2, vertical then horizontal.</summary>
    public const int WienerValues = 6;

    /// <summary>The values of each plane's self-guided reference: the two coded projection weights.</summary>
    public const int SelfGuidedValues = 2;

    /// <summary><c>av1_reset_loop_restoration</c>, for one plane.</summary>
    public static void Reset(Span<int> wiener, Span<int> selfGuided)
    {
        for (var pass = 0; pass < WienerValues; pass += 3)
        {
            wiener[pass] = 3;
            wiener[pass + 1] = -7;
            wiener[pass + 2] = 15;
        }

        selfGuided[0] = -32;
        selfGuided[1] = 31;
    }

    /// <summary>
    ///     The Wiener taps of a unit of <paramref name="plane" />, written to <paramref name="writer" /> when there is one,
    ///     and set as the plane's reference; returns the bits. Chroma has no tap 0.
    /// </summary>
    public static int WriteWiener(Av1RangeEncoder? writer, int plane, ReadOnlySpan<int> taps, Span<int> reference)
    {
        var bits = 0;
        for (var direction = 0; direction < 2; direction++)
        {
            var at = direction * 3;
            if (plane == 0)
                bits += Subexp(writer, 16, 1, reference[at] + 5, taps[at] + 5);
            bits += Subexp(writer, 32, 2, reference[at + 1] + 23, taps[at + 1] + 23);
            bits += Subexp(writer, 64, 3, reference[at + 2] + 17, taps[at + 2] + 17);
        }

        taps[..WienerValues].CopyTo(reference);
        return bits;
    }

    /// <summary>
    ///     The self-guided parameters of a unit, written to <paramref name="writer" /> when there is one, and set as the
    ///     plane's reference; returns the bits. A weight the parameter set does not code costs nothing.
    /// </summary>
    public static int WriteSelfGuided(Av1RangeEncoder? writer, int set, int xqd0, int xqd1, Span<int> reference)
    {
        writer?.Literal(4, (uint)set);
        var bits = 4;
        var (first, second) = Av1SelfGuidedFilter.PassesOf(set);
        if (first)
            bits += Subexp(writer, 128, 4, reference[0] + 96, xqd0 + 96);
        if (second)
            bits += Subexp(writer, 128, 4, reference[1] + 32, xqd1 + 32);
        reference[0] = xqd0;
        reference[1] = xqd1;
        return bits;
    }

    /// <summary><c>aom_write_primitive_refsubexpfin</c>: <paramref name="value" /> recentred on the reference, then coded.</summary>
    private static int Subexp(Av1RangeEncoder? writer, int n, int k, int reference, int value) =>
        (reference << 1) <= n
            ? SubexpFinite(writer, n, k, Recenter(reference, value))
            : SubexpFinite(writer, n, k, Recenter(n - 1 - reference, n - 1 - value));

    /// <summary><c>aom_write_primitive_subexpfin</c>.</summary>
    private static int SubexpFinite(Av1RangeEncoder? writer, int n, int k, int value)
    {
        var bits = 0;
        var i = 0;
        var mk = 0;
        while (true)
        {
            var b = i != 0 ? k + i - 1 : k;
            var a = 1 << b;
            if (n <= mk + (3 * a))
                return bits + Quniform(writer, n - mk, value - mk);
            var more = value >= mk + a;
            writer?.Bit(more ? 1 : 0);
            bits++;
            if (!more)
            {
                writer?.Literal(b, (uint)(value - mk));
                return bits + b;
            }

            i++;
            mk += a;
        }
    }

    /// <summary><c>aom_write_primitive_quniform</c>.</summary>
    private static int Quniform(Av1RangeEncoder? writer, int n, int value)
    {
        if (n <= 1)
            return 0;
        var l = 32 - int.LeadingZeroCount(n);
        var m = (1 << l) - n;
        if (value < m)
        {
            writer?.Literal(l - 1, (uint)value);
            return l - 1;
        }

        writer?.Literal(l - 1, (uint)(m + ((value - m) >> 1)));
        writer?.Bit((value - m) & 1);
        return l;
    }

    /// <summary><c>recenter_nonneg</c>.</summary>
    private static int Recenter(int reference, int value)
    {
        if (value > reference << 1)
            return value;
        return value >= reference ? (value - reference) << 1 : ((reference - value) << 1) - 1;
    }
}
