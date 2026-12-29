namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The inverse multiple component transforms of T.800 Annex G, on the first three components: the reversible one in
///     integers (G.2), the irreversible one in floating point (G.3).
/// </summary>
internal static class Jpeg2000ColourTransform
{
    public static void Reversible(Span<int> y, Span<int> u, Span<int> v)
    {
        for (var i = 0; i < y.Length; i++)
        {
            var green = y[i] - ((u[i] + v[i]) >> 2);
            var red = v[i] + green;
            var blue = u[i] + green;
            y[i] = red;
            u[i] = green;
            v[i] = blue;
        }
    }

    public static void Irreversible(Span<float> y, Span<float> cb, Span<float> cr)
    {
        for (var i = 0; i < y.Length; i++)
        {
            float luma = y[i], blue = cb[i], red = cr[i];
            y[i] = luma + 1.402f * red;
            cb[i] = luma - 0.344136f * blue - 0.714136f * red;
            cr[i] = luma + 1.772f * blue;
        }
    }
}
