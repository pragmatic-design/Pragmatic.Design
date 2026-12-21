using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     An image as the AV1 encoder works on it: 8-bit Y, Cb and Cr planes, the chroma halved both ways (4:2:0), each padded
///     by repeating its last column and row to the area the decoder reconstructs, the frame rounded up to 8×8 blocks
///     (<c>MiCols</c> and <c>MiRows</c> in 4×4 units, always even).
/// </summary>
/// <remarks>
///     The planes come from the shared array pool for one image (<see cref="Rent" />) and go back with
///     <see cref="Release" />; a pooled array can be longer than the plane, whose stride is <see cref="LumaWidth" /> or
///     <see cref="ChromaWidth" />.
/// </remarks>
internal sealed class Av1Planes
{
    public int Width { get; private set; }

    public int Height { get; private set; }

    /// <summary>The luma stride and padded width, a multiple of 8.</summary>
    public int LumaWidth { get; private set; }

    public int LumaHeight { get; private set; }

    public int ChromaWidth => LumaWidth >> 1;

    public int ChromaHeight => LumaHeight >> 1;

    public byte[] Y { get; private set; } = [];

    public byte[] U { get; private set; } = [];

    public byte[] V { get; private set; } = [];

    /// <summary>Planes for a <paramref name="width" /> × <paramref name="height" /> image, their samples unset.</summary>
    public void Rent(int width, int height)
    {
        Width = width;
        Height = height;
        LumaWidth = (width + 7) & ~7;
        LumaHeight = (height + 7) & ~7;
        Y = ArrayPool<byte>.Shared.Rent(LumaWidth * LumaHeight);
        U = ArrayPool<byte>.Shared.Rent(ChromaWidth * ChromaHeight);
        V = ArrayPool<byte>.Shared.Rent(ChromaWidth * ChromaHeight);
    }

    public void Release()
    {
        foreach (var plane in (ReadOnlySpan<byte[]>)[Y, U, V])
        {
            if (plane.Length > 0)
                ArrayPool<byte>.Shared.Return(plane);
        }

        Y = [];
        U = [];
        V = [];
    }

    /// <summary>
    ///     Sets the rented planes from <paramref name="rgba" />, sRGB as BT.601 YCbCr in full range, what the sequence header
    ///     declares; each chroma sample the rounded mean of its 2×2 pixels.
    /// </summary>
    public void FromRgba(ReadOnlySpan<byte> rgba)
    {
        var stride = LumaWidth;
        var chromaStride = ChromaWidth;
        for (var cy = 0; cy < ChromaHeight; cy++)
        {
            var top = Math.Min(2 * cy, Height - 1);
            var bottom = Math.Min((2 * cy) + 1, Height - 1);
            var topRow = rgba.Slice(top * Width * 4, Width * 4);
            var bottomRow = rgba.Slice(bottom * Width * 4, Width * 4);
            var yTop = Y.AsSpan(2 * cy * stride, stride);
            var yBottom = Y.AsSpan(((2 * cy) + 1) * stride, stride);
            for (var cx = 0; cx < chromaStride; cx++)
            {
                var left = Math.Min(2 * cx, Width - 1) * 4;
                var right = Math.Min((2 * cx) + 1, Width - 1) * 4;
                // Cb and Cr in 16-bit fixed point, summed over the four pixels before rounding.
                var cb = 0;
                var cr = 0;
                yTop[2 * cx] = Convert(topRow[left..], ref cb, ref cr);
                yTop[(2 * cx) + 1] = Convert(topRow[right..], ref cb, ref cr);
                yBottom[2 * cx] = Convert(bottomRow[left..], ref cb, ref cr);
                yBottom[(2 * cx) + 1] = Convert(bottomRow[right..], ref cb, ref cr);
                U[(cy * chromaStride) + cx] = Clamp(((cb + (1 << 17)) >> 18) + 128);
                V[(cy * chromaStride) + cx] = Clamp(((cr + (1 << 17)) >> 18) + 128);
            }
        }
    }

    // 16-bit fixed point: Y = .299R + .587G + .114B; Cb = (B - Y) / 1.772; Cr = (R - Y) / 1.402.
    private static byte Convert(ReadOnlySpan<byte> pixel, ref int cb, ref int cr)
    {
        int r = pixel[0], g = pixel[1], b = pixel[2];
        cb += (-11059 * r) - (21709 * g) + (32768 * b);
        cr += (32768 * r) - (27439 * g) - (5329 * b);
        return (byte)(((19595 * r) + (38470 * g) + (7471 * b) + 32768) >> 16);
    }

    private static byte Clamp(int value) => (byte)Math.Clamp(value, 0, 255);
}
