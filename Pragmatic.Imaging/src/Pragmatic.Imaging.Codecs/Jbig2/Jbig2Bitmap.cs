namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     A JBIG2 bitmap: one bit a pixel, rows of whole bytes, the most significant bit first, 1 for black (T.88 4.2). The
///     bits past the width in a row's last byte stay 0.
/// </summary>
internal sealed class Jbig2Bitmap
{
    private byte[] _data;

    public Jbig2Bitmap(int width, int height, bool black = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        Width = width;
        Height = height;
        Stride = (int)(((long)width + 7) >> 3);
        _data = new byte[(long)Stride * height];
        if (black)
            Fill(0, height);
    }

    public int Width { get; }

    public int Height { get; private set; }

    public int Stride { get; }

    public Span<byte> Row(int y) => _data.AsSpan(y * Stride, Stride);

    /// <summary>The pixel at (x, y), 0 outside the bitmap: every template reads a pixel off the edge as white.</summary>
    public int Get(int x, int y) =>
        (uint)x < (uint)Width && (uint)y < (uint)Height ? (_data[y * Stride + (x >> 3)] >> (7 - (x & 7))) & 1 : 0;

    /// <summary>Makes the pixel at (x, y), which is in the bitmap and white, black.</summary>
    public void SetBlack(int x, int y) => _data[y * Stride + (x >> 3)] |= (byte)(0x80 >> (x & 7));

    public void CopyRow(int from, int to) => Row(from).CopyTo(Row(to));

    /// <summary>Lengthens the bitmap to <paramref name="height" /> rows, the new ones of the colour given.</summary>
    public void GrowTo(int height, bool black)
    {
        if (height <= Height)
            return;
        var old = Height;
        Array.Resize(ref _data, checked(Stride * height));
        Height = height;
        if (black)
            Fill(old, height);
    }

    /// <summary>The <paramref name="width" /> x <paramref name="height" /> area at (x, y), white where it leaves the bitmap.</summary>
    public Jbig2Bitmap Area(long x, long y, int width, int height)
    {
        var area = new Jbig2Bitmap(width, height);
        area.Compose(this, -x, -y, Jbig2Combination.Replace);
        return area;
    }

    /// <summary>Combines <paramref name="source" /> into this bitmap with its top left at (x, y), clipped to this bitmap (T.88 6.1, 7.4.1.5).</summary>
    public void Compose(Jbig2Bitmap source, long x, long y, Jbig2Combination combination)
    {
        // Clamped while still long: a region's offset is a uint32 in the stream, past what an int holds.
        var top = (int)Math.Clamp(y, 0, Height);
        var bottom = (int)Math.Clamp(y + source.Height, 0, Height);
        var left = (int)Math.Clamp(x, 0, Width);
        var right = (int)Math.Clamp(x + source.Width, 0, Width);
        for (var row = top; row < bottom; row++)
        {
            var from = (int)(row - y);
            for (var column = left; column < right; column++)
            {
                var value = source.Get((int)(column - x), from);
                var here = Get(column, row);
                var result = combination switch
                {
                    Jbig2Combination.Or => here | value,
                    Jbig2Combination.And => here & value,
                    Jbig2Combination.Xor => here ^ value,
                    Jbig2Combination.Xnor => 1 - (here ^ value),
                    _ => value,
                };
                if (result != here)
                    _data[row * Stride + (column >> 3)] ^= (byte)(0x80 >> (column & 7));
            }
        }
    }

    private void Fill(int from, int to)
    {
        for (var y = from; y < to; y++)
        {
            var row = Row(y);
            row.Fill(0xFF);
            if ((Width & 7) != 0)
                row[^1] = (byte)(0xFF << (8 - (Width & 7)));
        }
    }
}
