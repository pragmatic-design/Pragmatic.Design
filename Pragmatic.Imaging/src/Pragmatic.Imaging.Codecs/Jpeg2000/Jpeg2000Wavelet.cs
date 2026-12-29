using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The inverse discrete wavelet transform (T.800 F.3): from the lowest resolution up, each level's rows, then its
///     columns, are interleaved from their low and high halves and lifted back, the reversible 5/3 filter in integers
///     (F.3.8.1), the irreversible 9/7 in floating point (F.3.8.2). The parity of a level's first sample on the
///     reference grid decides which samples are low-pass, and the signal is extended symmetrically at both ends.
/// </summary>
/// <remarks>
///     A tile-component's coefficients sit in one buffer of its width: at each level the lower resolution fills the
///     top left, and its HL, LH and HH subbands the rest of the level's rectangle, as Tier-1 placed them.
/// </remarks>
internal static class Jpeg2000Wavelet
{
    private const float Alpha = -1.586134342059924f, Beta = -0.052980118572961f, Gamma = 0.882911075530934f, Delta = 0.443506852043971f;
    private const float K = 1.230174104914001f;

    public static void Reversible(Span<int> buffer, int stride, Jpeg2000Resolution[] resolutions)
    {
        var line = new int[Math.Max(LongestSide(resolutions), 1)];
        var strip = new Vector<int>[Math.Max(LongestSide(resolutions), 1)];
        for (var r = 1; r < resolutions.Length; r++)
        {
            var level = resolutions[r];
            int width = level.Width, height = level.Height;
            int columnParity = (int)(level.X0 & 1), rowParity = (int)(level.Y0 & 1);
            for (var y = 0; y < height; y++)
                Lift53(buffer.Slice(y * stride, width), 1, width, columnParity, line);
            for (var x = Jpeg2000WaveletColumns.Reversible(buffer, stride, width, height, rowParity, strip); x < width; x++)
                Lift53(buffer[x..], stride, height, rowParity, line);
        }
    }

    public static void Irreversible(Span<float> buffer, int stride, Jpeg2000Resolution[] resolutions)
    {
        var line = new float[Math.Max(LongestSide(resolutions), 1)];
        var strip = new Vector<float>[Math.Max(LongestSide(resolutions), 1)];
        for (var r = 1; r < resolutions.Length; r++)
        {
            var level = resolutions[r];
            int width = level.Width, height = level.Height;
            int columnParity = (int)(level.X0 & 1), rowParity = (int)(level.Y0 & 1);
            for (var y = 0; y < height; y++)
                Lift97(buffer.Slice(y * stride, width), 1, width, columnParity, line);
            for (var x = Jpeg2000WaveletColumns.Irreversible(buffer, stride, width, height, rowParity, strip); x < width; x++)
                Lift97(buffer[x..], stride, height, rowParity, line);
        }
    }

    private static int LongestSide(Jpeg2000Resolution[] resolutions) => Math.Max(resolutions[^1].Width, resolutions[^1].Height);

    // The samples of a line, step apart: low-pass first, then high-pass; afterwards, the reconstructed signal.
    private static void Lift53(Span<int> samples, int step, int length, int parity, int[] line)
    {
        if (length == 0)
            return;
        if (length == 1)
        {
            // A lone sample at an odd position is high-pass, and is halved (F.3.7).
            if (parity == 1)
                samples[0] /= 2;
            return;
        }

        Interleave(samples, step, length, parity, line);
        // Even positions on the grid (low-pass) first, then odd ones. Only the first and last position of a step can
        // reach past the line, and mirror back to their one neighbour inside it (F.3.7); the rest read both directly.
        var last = length - 1;
        var i = parity;
        if (i == 0)
        {
            line[0] -= (2 * line[1] + 2) >> 2;
            i = 2;
        }

        for (; i < last; i += 2)
            line[i] -= (line[i - 1] + line[i + 1] + 2) >> 2;
        if (i == last)
            line[i] -= (2 * line[i - 1] + 2) >> 2;

        i = 1 - parity;
        if (i == 0)
        {
            line[0] += line[1];
            i = 2;
        }

        for (; i < last; i += 2)
            line[i] += (line[i - 1] + line[i + 1]) >> 1;
        if (i == last)
            line[i] += line[i - 1];
        if (step == 1)
            line.AsSpan(0, length).CopyTo(samples);
        else
        {
            for (i = 0; i < length; i++)
                samples[i * step] = line[i];
        }
    }

    private static void Lift97(Span<float> samples, int step, int length, int parity, float[] line)
    {
        if (length == 0)
            return;
        if (length == 1)
        {
            if (parity == 1)
                samples[0] /= 2;
            return;
        }

        Interleave(samples, step, length, parity, line);
        int even = parity, odd = 1 - parity;
        for (var i = even; i < length; i += 2)
            line[i] *= K;
        for (var i = odd; i < length; i += 2)
            line[i] *= 1 / K;
        Step97(line, even, length, Delta);
        Step97(line, odd, length, Gamma);
        Step97(line, even, length, Beta);
        Step97(line, odd, length, Alpha);
        if (step == 1)
            line.AsSpan(0, length).CopyTo(samples);
        else
        {
            for (var i = 0; i < length; i++)
                samples[i * step] = line[i];
        }
    }

    // One lifting step of the 9/7 over the positions from start, two apart; as in Lift53, only the ends mirror.
    private static void Step97(float[] line, int start, int length, float factor)
    {
        var last = length - 1;
        var i = start;
        if (i == 0)
        {
            line[0] -= factor * (line[1] + line[1]);
            i = 2;
        }

        for (; i < last; i += 2)
            line[i] -= factor * (line[i - 1] + line[i + 1]);
        if (i == last)
            line[i] -= factor * (line[i - 1] + line[i - 1]);
    }

    // The low-pass half fills the positions of the parity of the grid's even samples, the high-pass half the others.
    private static void Interleave<T>(Span<T> samples, int step, int length, int parity, T[] line)
    {
        var lows = (length + 1 - parity) / 2;
        for (var k = 0; k < lows; k++)
            line[2 * k + parity] = samples[k * step];
        for (var k = 0; k < length - lows; k++)
            line[2 * k + 1 - parity] = samples[(lows + k) * step];
    }
}
