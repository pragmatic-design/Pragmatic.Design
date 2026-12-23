// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The deblocking filters of libaom's <c>aom_dsp/loopfilter.c</c> at 8 bits: 4, 6, 8 and 14 taps across one edge,
///     four samples along it. <c>across</c> steps from one side of the edge to the other (1 for a vertical edge, the
///     stride for a horizontal one) and <c>along</c> from one sample of the edge to the next.
/// </summary>
internal static class Av1EdgeFilters
{
    public static void Filter4(byte[] s, int at, int across, int along, int blimit, int limit, int thresh)
    {
        for (var i = 0; i < 4; i++, at += along)
        {
            int p1 = s[at - 2 * across], p0 = s[at - across], q0 = s[at], q1 = s[at + across];
            if (Exceeds(limit, p1, p0) || Exceeds(limit, q1, q0) || EdgeExceeds(blimit, p1, p0, q0, q1))
                continue;
            Narrow(s, at, across, thresh);
        }
    }

    public static void Filter6(byte[] s, int at, int across, int along, int blimit, int limit, int thresh)
    {
        for (var i = 0; i < 4; i++, at += along)
        {
            int p2 = s[at - 3 * across], p1 = s[at - 2 * across], p0 = s[at - across];
            int q0 = s[at], q1 = s[at + across], q2 = s[at + 2 * across];
            if (Exceeds(limit, p2, p1) || Exceeds(limit, p1, p0) || Exceeds(limit, q1, q0) || Exceeds(limit, q2, q1)
                || EdgeExceeds(blimit, p1, p0, q0, q1))
                continue;
            if (Exceeds(1, p1, p0) || Exceeds(1, q1, q0) || Exceeds(1, p2, p0) || Exceeds(1, q2, q0))
            {
                Narrow(s, at, across, thresh);
                continue;
            }

            // 5-tap filter [1, 2, 2, 2, 1]
            s[at - 2 * across] = (byte)((p2 * 3 + p1 * 2 + p0 * 2 + q0 + 4) >> 3);
            s[at - across] = (byte)((p2 + p1 * 2 + p0 * 2 + q0 * 2 + q1 + 4) >> 3);
            s[at] = (byte)((p1 + p0 * 2 + q0 * 2 + q1 * 2 + q2 + 4) >> 3);
            s[at + across] = (byte)((p0 + q0 * 2 + q1 * 2 + q2 * 3 + 4) >> 3);
        }
    }

    public static void Filter8(byte[] s, int at, int across, int along, int blimit, int limit, int thresh)
    {
        for (var i = 0; i < 4; i++, at += along)
        {
            int p3 = s[at - 4 * across], p2 = s[at - 3 * across], p1 = s[at - 2 * across], p0 = s[at - across];
            int q0 = s[at], q1 = s[at + across], q2 = s[at + 2 * across], q3 = s[at + 3 * across];
            if (!Mask(limit, blimit, p3, p2, p1, p0, q0, q1, q2, q3))
                continue;
            if (!Flat(p3, p2, p1, p0, q0, q1, q2, q3))
            {
                Narrow(s, at, across, thresh);
                continue;
            }

            Wide7(s, at, across, p3, p2, p1, p0, q0, q1, q2, q3);
        }
    }

    public static void Filter14(byte[] s, int at, int across, int along, int blimit, int limit, int thresh)
    {
        for (var i = 0; i < 4; i++, at += along)
        {
            int p3 = s[at - 4 * across], p2 = s[at - 3 * across], p1 = s[at - 2 * across], p0 = s[at - across];
            int q0 = s[at], q1 = s[at + across], q2 = s[at + 2 * across], q3 = s[at + 3 * across];
            if (!Mask(limit, blimit, p3, p2, p1, p0, q0, q1, q2, q3))
                continue;
            if (!Flat(p3, p2, p1, p0, q0, q1, q2, q3))
            {
                Narrow(s, at, across, thresh);
                continue;
            }

            int p6 = s[at - 7 * across], p5 = s[at - 6 * across], p4 = s[at - 5 * across];
            int q4 = s[at + 4 * across], q5 = s[at + 5 * across], q6 = s[at + 6 * across];
            if (!Flat(p6, p5, p4, p0, q0, q4, q5, q6))
            {
                Wide7(s, at, across, p3, p2, p1, p0, q0, q1, q2, q3);
                continue;
            }

            // 13-tap filter [1, 1, 1, 1, 1, 2, 2, 2, 1, 1, 1, 1, 1]
            s[at - 6 * across] = (byte)((p6 * 7 + p5 * 2 + p4 * 2 + p3 + p2 + p1 + p0 + q0 + 8) >> 4);
            s[at - 5 * across] = (byte)((p6 * 5 + p5 * 2 + p4 * 2 + p3 * 2 + p2 + p1 + p0 + q0 + q1 + 8) >> 4);
            s[at - 4 * across] = (byte)((p6 * 4 + p5 + p4 * 2 + p3 * 2 + p2 * 2 + p1 + p0 + q0 + q1 + q2 + 8) >> 4);
            s[at - 3 * across] = (byte)((p6 * 3 + p5 + p4 + p3 * 2 + p2 * 2 + p1 * 2 + p0 + q0 + q1 + q2 + q3 + 8) >> 4);
            s[at - 2 * across] = (byte)((p6 * 2 + p5 + p4 + p3 + p2 * 2 + p1 * 2 + p0 * 2 + q0 + q1 + q2 + q3 + q4 + 8) >> 4);
            s[at - across] = (byte)((p6 + p5 + p4 + p3 + p2 + p1 * 2 + p0 * 2 + q0 * 2 + q1 + q2 + q3 + q4 + q5 + 8) >> 4);
            s[at] = (byte)((p5 + p4 + p3 + p2 + p1 + p0 * 2 + q0 * 2 + q1 * 2 + q2 + q3 + q4 + q5 + q6 + 8) >> 4);
            s[at + across] = (byte)((p4 + p3 + p2 + p1 + p0 + q0 * 2 + q1 * 2 + q2 * 2 + q3 + q4 + q5 + q6 * 2 + 8) >> 4);
            s[at + 2 * across] = (byte)((p3 + p2 + p1 + p0 + q0 + q1 * 2 + q2 * 2 + q3 * 2 + q4 + q5 + q6 * 3 + 8) >> 4);
            s[at + 3 * across] = (byte)((p2 + p1 + p0 + q0 + q1 + q2 * 2 + q3 * 2 + q4 * 2 + q5 + q6 * 4 + 8) >> 4);
            s[at + 4 * across] = (byte)((p1 + p0 + q0 + q1 + q2 + q3 * 2 + q4 * 2 + q5 * 2 + q6 * 5 + 8) >> 4);
            s[at + 5 * across] = (byte)((p0 + q0 + q1 + q2 + q3 + q4 * 2 + q5 * 2 + q6 * 7 + 8) >> 4);
        }
    }

    /// <summary><c>filter8</c>'s flat branch: the 7-tap filter [1, 1, 1, 2, 1, 1, 1].</summary>
    private static void Wide7(byte[] s, int at, int across, int p3, int p2, int p1, int p0, int q0, int q1, int q2, int q3)
    {
        s[at - 3 * across] = (byte)((p3 + p3 + p3 + 2 * p2 + p1 + p0 + q0 + 4) >> 3);
        s[at - 2 * across] = (byte)((p3 + p3 + p2 + 2 * p1 + p0 + q0 + q1 + 4) >> 3);
        s[at - across] = (byte)((p3 + p2 + p1 + 2 * p0 + q0 + q1 + q2 + 4) >> 3);
        s[at] = (byte)((p2 + p1 + p0 + 2 * q0 + q1 + q2 + q3 + 4) >> 3);
        s[at + across] = (byte)((p1 + p0 + q0 + 2 * q1 + q2 + q3 + q3 + 4) >> 3);
        s[at + 2 * across] = (byte)((p0 + q0 + q1 + 2 * q2 + q3 + q3 + q3 + 4) >> 3);
    }

    /// <summary><c>filter4</c>, the narrow filter, on a sample whose mask passed.</summary>
    private static void Narrow(byte[] s, int at, int across, int thresh)
    {
        int op1 = s[at - 2 * across], op0 = s[at - across], oq0 = s[at], oq1 = s[at + across];
        var ps1 = (sbyte)(op1 ^ 0x80);
        var ps0 = (sbyte)(op0 ^ 0x80);
        var qs0 = (sbyte)(oq0 ^ 0x80);
        var qs1 = (sbyte)(oq1 ^ 0x80);
        var hev = Exceeds(thresh, op1, op0) || Exceeds(thresh, oq1, oq0);

        // The outer taps only where the edge varies much.
        var filter = hev ? Clamp(ps1 - qs1) : 0;
        filter = Clamp(filter + 3 * (qs0 - ps0));

        // One side rounds by 4, the other by 3.
        var filter1 = Clamp(filter + 4) >> 3;
        var filter2 = Clamp(filter + 3) >> 3;
        s[at] = (byte)(Clamp(qs0 - filter1) ^ 0x80);
        s[at - across] = (byte)(Clamp(ps0 + filter2) ^ 0x80);

        if (hev)
            return;
        filter = (filter1 + 1) >> 1;
        s[at + across] = (byte)(Clamp(qs1 - filter) ^ 0x80);
        s[at - 2 * across] = (byte)(Clamp(ps1 + filter) ^ 0x80);
    }

    /// <summary><c>filter_mask</c>: whether the edge is filtered at all.</summary>
    private static bool Mask(int limit, int blimit, int p3, int p2, int p1, int p0, int q0, int q1, int q2, int q3) =>
        !(Exceeds(limit, p3, p2) || Exceeds(limit, p2, p1) || Exceeds(limit, p1, p0) || Exceeds(limit, q1, q0)
          || Exceeds(limit, q2, q1) || Exceeds(limit, q3, q2) || EdgeExceeds(blimit, p1, p0, q0, q1));

    /// <summary><c>flat_mask4</c> with a threshold of 1: every sample within one of the ones beside the edge.</summary>
    private static bool Flat(int p3, int p2, int p1, int p0, int q0, int q1, int q2, int q3) =>
        !(Exceeds(1, p1, p0) || Exceeds(1, q1, q0) || Exceeds(1, p2, p0) || Exceeds(1, q2, q0) || Exceeds(1, p3, p0)
          || Exceeds(1, q3, q0));

    private static bool Exceeds(int limit, int a, int b) => Math.Abs(a - b) > limit;

    private static bool EdgeExceeds(int blimit, int p1, int p0, int q0, int q1) =>
        Math.Abs(p0 - q0) * 2 + Math.Abs(p1 - q1) / 2 > blimit;

    /// <summary><c>signed_char_clamp</c>.</summary>
    private static int Clamp(int value) => Math.Clamp(value, -128, 127);
}
