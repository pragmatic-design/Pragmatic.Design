using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     <see cref="BoxReduce.Half" /> on opaque 8-bit RGBA, a pair of rows at a time: the even row is kept until its odd partner arrives,
///     and a last even row with no partner is paired with itself, as the whole-image halving pairs it. The same row functions, so the same
///     bytes.
/// </summary>
internal sealed class HalvingRowSink : IRowSink, IDisposable
{
    private readonly int _sourceWidth;
    private readonly int _sourceHeight;
    private readonly IRowSink _next;
    private readonly byte[] _even;
    private readonly ushort[] _sums;
    private readonly byte[] _half;
    private int _row;

    public HalvingRowSink(int sourceWidth, int sourceHeight, IRowSink next)
    {
        _sourceWidth = sourceWidth;
        _sourceHeight = sourceHeight;
        _next = next;
        _even = ArrayPool<byte>.Shared.Rent(sourceWidth * 4);
        _sums = ArrayPool<ushort>.Shared.Rent(sourceWidth * 4);
        _half = ArrayPool<byte>.Shared.Rent((sourceWidth + 1) / 2 * 4);
    }

    /// <summary>The halved size: the rows this sink passes on.</summary>
    public static (int Width, int Height) Halved(int width, int height) => ((width + 1) / 2, (height + 1) / 2);

    public void Accept(Span<byte> row)
    {
        var rowBytes = _sourceWidth * 4;
        var index = _row++;
        if ((index & 1) == 0)
        {
            if (index < _sourceHeight - 1)
            {
                row[..rowBytes].CopyTo(_even);
                return;
            }

            Emit(row[..rowBytes], row[..rowBytes]);
            return;
        }

        Emit(_even.AsSpan(0, rowBytes), row[..rowBytes]);
    }

    private void Emit(ReadOnlySpan<byte> row0, ReadOnlySpan<byte> row1)
    {
        var sums = _sums.AsSpan(0, _sourceWidth * 4);
        var half = _half.AsSpan(0, (_sourceWidth + 1) / 2 * 4);
        BoxReduce.SumRows(row0, row1, sums);
        BoxReduce.PairPixels(sums, _sourceWidth, half);
        _next.Accept(half);
    }

    public void Dispose()
    {
        ArrayPool<byte>.Shared.Return(_even);
        ArrayPool<ushort>.Shared.Return(_sums);
        ArrayPool<byte>.Shared.Return(_half);
    }
}
