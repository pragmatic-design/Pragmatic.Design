using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     <see cref="BoxReduce.Half" /> on opaque 8-bit RGBA, a few rows at a time. On an even height the even row is kept until its odd
///     partner arrives. On an odd one the tent of an output row reads the odd row above its even row, the even row and the odd row below
///     (#1086): the odd row above is kept with the even one, the first row stands in for the one above it, and the last for the one below.
///     The same row functions, so the same bytes as the whole-image halving.
/// </summary>
internal sealed class HalvingRowSink : IRowSink, IDisposable
{
    private readonly int _sourceWidth;
    private readonly int _sourceHeight;
    private readonly bool _tent;
    private readonly IRowSink _next;
    private readonly byte[] _above;
    private readonly byte[] _even;
    private readonly ushort[] _sums;
    private readonly byte[] _half;
    private int _row;

    public HalvingRowSink(int sourceWidth, int sourceHeight, IRowSink next)
    {
        _sourceWidth = sourceWidth;
        _sourceHeight = sourceHeight;
        _tent = sourceHeight % 2 != 0;
        _next = next;
        _above = _tent ? ArrayPool<byte>.Shared.Rent(sourceWidth * 4) : [];
        _even = ArrayPool<byte>.Shared.Rent(sourceWidth * 4);
        _sums = ArrayPool<ushort>.Shared.Rent(sourceWidth * 4);
        _half = ArrayPool<byte>.Shared.Rent((sourceWidth + 1) / 2 * 4);
    }

    /// <summary>The halved size: the rows this sink passes on.</summary>
    public static (int Width, int Height) Halved(int width, int height) => ((width + 1) / 2, (height + 1) / 2);

    public void Accept(Span<byte> row)
    {
        var rowBytes = _sourceWidth * 4;
        var source = row[..rowBytes];
        var index = _row++;
        if ((index & 1) == 0)
        {
            if (_tent && index == 0)
                source.CopyTo(_above);
            if (index < _sourceHeight - 1)
            {
                source.CopyTo(_even);
                return;
            }

            // The last row of an odd height, which stands in for the row below it.
            Emit(_above.AsSpan(0, rowBytes), source, source);
            return;
        }

        if (!_tent)
        {
            Emit(_even.AsSpan(0, rowBytes), source);
            return;
        }

        Emit(_above.AsSpan(0, rowBytes), _even.AsSpan(0, rowBytes), source);
        source.CopyTo(_above);
    }

    private void Emit(ReadOnlySpan<byte> row0, ReadOnlySpan<byte> row1)
    {
        var sums = _sums.AsSpan(0, _sourceWidth * 4);
        BoxReduce.SumRows(row0, row1, sums);
        Pass(sums);
    }

    private void Emit(ReadOnlySpan<byte> above, ReadOnlySpan<byte> centre, ReadOnlySpan<byte> below)
    {
        var sums = _sums.AsSpan(0, _sourceWidth * 4);
        BoxReduce.SumTent(above, centre, below, sums);
        Pass(sums);
    }

    private void Pass(ReadOnlySpan<ushort> sums)
    {
        var half = _half.AsSpan(0, (_sourceWidth + 1) / 2 * 4);
        BoxReduce.Reduce(sums, _sourceWidth, _tent, half);
        _next.Accept(half);
    }

    public void Dispose()
    {
        if (_tent)
            ArrayPool<byte>.Shared.Return(_above);
        ArrayPool<byte>.Shared.Return(_even);
        ArrayPool<ushort>.Shared.Return(_sums);
        ArrayPool<byte>.Shared.Return(_half);
    }
}
