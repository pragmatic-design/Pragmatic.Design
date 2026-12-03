using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Writes a row of coverage into a grey mask, <c>width</c> bytes a row, 0 to 255, rounded, and keeps the rectangle of
///     the rows it wrote: outside it the mask holds what it held before.
/// </summary>
internal unsafe struct MaskSink(byte* mask, int width) : ICoverageSink
{
    public PixelRectangle Written { get; private set; }

    public void Row(int y, int left, ReadOnlySpan<float> coverage)
    {
        var row = new Span<byte>(mask + (long)y * width + left, coverage.Length);
        var x = 0;
        // Coverage runs from 0 to 1, so truncating it times 255 plus a half rounds as the scalar clamp does.
        if (Vector.IsHardwareAccelerated && coverage.Length >= Vector<byte>.Count)
        {
            var lanes = Vector<float>.Count;
            var scale = new Vector<float>(255f);
            var half = new Vector<float>(0.5f);
            for (; x + Vector<byte>.Count <= coverage.Length; x += Vector<byte>.Count)
            {
                var a = Vector.ConvertToInt32(new Vector<float>(coverage[x..]) * scale + half);
                var b = Vector.ConvertToInt32(new Vector<float>(coverage[(x + lanes)..]) * scale + half);
                var c = Vector.ConvertToInt32(new Vector<float>(coverage[(x + 2 * lanes)..]) * scale + half);
                var d = Vector.ConvertToInt32(new Vector<float>(coverage[(x + 3 * lanes)..]) * scale + half);
                Vector.AsVectorByte(Vector.Narrow(Vector.Narrow(a, b), Vector.Narrow(c, d))).CopyTo(row[x..]);
            }
        }

        for (; x < coverage.Length; x++)
            row[x] = (byte)Math.Clamp(coverage[x] * 255f + 0.5f, 0f, 255f);

        var written = new PixelRectangle(left, y, left + coverage.Length, y + 1);
        Written = Written.IsEmpty
            ? written
            : new PixelRectangle(Math.Min(Written.Left, written.Left), Math.Min(Written.Top, written.Top),
                Math.Max(Written.Right, written.Right), Math.Max(Written.Bottom, written.Bottom));
    }
}
