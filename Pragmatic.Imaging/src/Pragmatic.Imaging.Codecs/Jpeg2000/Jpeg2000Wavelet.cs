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
        for (var r = 1; r < resolutions.Length; r++)
        {
            var level = resolutions[r];
            int width = level.Width, height = level.Height;
            int columnParity = (int)(level.X0 & 1), rowParity = (int)(level.Y0 & 1);
            for (var y = 0; y < height; y++)
                Lift53(buffer.Slice(y * stride, width), 1, width, columnParity, line);
            for (var x = 0; x < width; x++)
                Lift53(buffer[x..], stride, height, rowParity, line);
        }
    }

    public static void Irreversible(Span<float> buffer, int stride, Jpeg2000Resolution[] resolutions)
    {
        var line = new float[Math.Max(LongestSide(resolutions), 1)];
        for (var r = 1; r < resolutions.Length; r++)
        {
            var level = resolutions[r];
            int width = level.Width, height = level.Height;
            int columnParity = (int)(level.X0 & 1), rowParity = (int)(level.Y0 & 1);
            for (var y = 0; y < height; y++)
                Lift97(buffer.Slice(y * stride, width), 1, width, columnParity, line);
            for (var x = 0; x < width; x++)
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
        // Even positions on the grid (low-pass) first, then odd ones.
        for (var i = parity; i < length; i += 2)
            line[i] -= (At(line, i - 1, length) + At(line, i + 1, length) + 2) >> 2;
        for (var i = 1 - parity; i < length; i += 2)
            line[i] += (At(line, i - 1, length) + At(line, i + 1, length)) >> 1;
        for (var i = 0; i < length; i++)
            samples[i * step] = line[i];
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
        for (var i = even; i < length; i += 2)
            line[i] -= Delta * (At(line, i - 1, length) + At(line, i + 1, length));
        for (var i = odd; i < length; i += 2)
            line[i] -= Gamma * (At(line, i - 1, length) + At(line, i + 1, length));
        for (var i = even; i < length; i += 2)
            line[i] -= Beta * (At(line, i - 1, length) + At(line, i + 1, length));
        for (var i = odd; i < length; i += 2)
            line[i] -= Alpha * (At(line, i - 1, length) + At(line, i + 1, length));
        for (var i = 0; i < length; i++)
            samples[i * step] = line[i];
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

    // Whole-sample symmetric extension (F.3.7): a position before the start or past the end mirrors back into the line.
    private static T At<T>(T[] line, int i, int length) => line[i < 0 ? -i : i >= length ? 2 * (length - 1) - i : i];
}
