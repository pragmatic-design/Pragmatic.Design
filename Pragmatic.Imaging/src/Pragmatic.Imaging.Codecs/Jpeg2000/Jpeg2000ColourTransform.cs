using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The inverse multiple component transforms of T.800 Annex G, on the first three components: the reversible one in
///     integers (G.2), the irreversible one in floating point (G.3). A vector of samples at a time, the rest one by one,
///     with the same arithmetic.
/// </summary>
internal static class Jpeg2000ColourTransform
{
    public static void Reversible(Span<int> y, Span<int> u, Span<int> v)
    {
        var i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            for (; i <= y.Length - Vector<int>.Count; i += Vector<int>.Count)
            {
                var luma = new Vector<int>(y[i..]);
                var blueDifference = new Vector<int>(u[i..]);
                var redDifference = new Vector<int>(v[i..]);
                var green = luma - Vector.ShiftRightArithmetic(blueDifference + redDifference, 2);
                (redDifference + green).CopyTo(y[i..]);
                green.CopyTo(u[i..]);
                (blueDifference + green).CopyTo(v[i..]);
            }
        }

        for (; i < y.Length; i++)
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
        var i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            for (; i <= y.Length - Vector<float>.Count; i += Vector<float>.Count)
            {
                var luma = new Vector<float>(y[i..]);
                var blue = new Vector<float>(cb[i..]);
                var red = new Vector<float>(cr[i..]);
                (luma + 1.402f * red).CopyTo(y[i..]);
                (luma - 0.344136f * blue - 0.714136f * red).CopyTo(cb[i..]);
                (luma + 1.772f * blue).CopyTo(cr[i..]);
            }
        }

        for (; i < y.Length; i++)
        {
            float luma = y[i], blue = cb[i], red = cr[i];
            y[i] = luma + 1.402f * red;
            cb[i] = luma - 0.344136f * blue - 0.714136f * red;
            cr[i] = luma + 1.772f * blue;
        }
    }
}
