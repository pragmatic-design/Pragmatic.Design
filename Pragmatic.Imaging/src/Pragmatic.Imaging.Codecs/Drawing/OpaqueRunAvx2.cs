using System.Numerics;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     The vector form of <see cref="PaintSink" />'s blend of one colour over a run of opaque 8-bit RGBA pixels, eight pixels
///     at a time: each byte widened straight to an integer, the same float mix, truncated and packed back. The portable
///     vectors widen and narrow through 16-bit steps whose shuffles, all on one execution port, cost more than the mix.
/// </summary>
internal static class OpaqueRunAvx2
{
    public static bool IsSupported => Avx2.IsSupported;

    /// <summary>
    ///     Mixes each channel of a whole multiple of eight pixels toward <paramref name="colour" /> (channels 0 to 255, alpha
    ///     255) by <paramref name="amount" />; returns how many bytes it did, for the scalar tail.
    /// </summary>
    /// <remarks>
    ///     The mix lies within 0.5 and 255.5, so truncating it rounds as To8 does, and the packs, which saturate, never
    ///     clip it.
    /// </remarks>
    public static unsafe int Mix(Span<byte> run, Vector4 colour, float amount)
    {
        var count = run.Length & ~31;
        if (count == 0)
            return 0;

        var target = Vector256.Create(colour.X, colour.Y, colour.Z, 255f, colour.X, colour.Y, colour.Z, 255f);
        var by = Vector256.Create(amount);
        var half = Vector256.Create(0.5f);
        // The packs work within each 128-bit half: this puts the eight 4-byte pixels back in order.
        var order = Vector256.Create(0, 4, 1, 5, 2, 6, 3, 7);
        fixed (byte* p = run)
        {
            for (var i = 0; i < count; i += 32)
            {
                var a = Blend(Avx2.ConvertToVector256Int32(p + i), target, by, half);
                var b = Blend(Avx2.ConvertToVector256Int32(p + i + 8), target, by, half);
                var c = Blend(Avx2.ConvertToVector256Int32(p + i + 16), target, by, half);
                var d = Blend(Avx2.ConvertToVector256Int32(p + i + 24), target, by, half);
                var bytes = Avx2.PackUnsignedSaturate(Avx2.PackSignedSaturate(a, b), Avx2.PackSignedSaturate(c, d));
                Avx.Store(p + i, Avx2.PermuteVar8x32(bytes.AsInt32(), order).AsByte());
            }
        }

        return count;
    }

    private static Vector256<int> Blend(Vector256<int> pixels, Vector256<float> target, Vector256<float> by, Vector256<float> half)
    {
        var under = Avx.ConvertToVector256Single(pixels);
        return Avx.ConvertToVector256Int32WithTruncation(under + (target - under) * by + half);
    }
}
