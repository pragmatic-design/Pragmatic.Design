using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Pragmatic.Imaging.Codecs.Jpeg.JpegCoefficientCoding;

namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>
///     The first pass of optimised coding: the block's symbols into a compact stream, counted per table,
///     so that the Huffman tables can be fitted before anything is written. The stream is a chain of
///     segments rented as the blocks fill them, so it holds what the image produced: a flat block is two
///     symbols, and room for the most a block can take (65) would be thirty times that.
/// </summary>
internal struct JpegCountingEmitter : IJpegBlockEmitter, IDisposable
{
    /// <summary>
    ///     8,192 symbols, 32 KB: below the large object heap's threshold, and small enough that the last one's
    ///     unused room is a fraction of a thumbnail's stream.
    /// </summary>
    internal const int SegmentLength = 8192;

    // A DC and one per AC position, a ZRL counting as a position's worth, and one spare: what one block can add.
    private const int MostABlockAdds = 66;

    /// <summary>
    ///     One entry of the symbol stream. Kind: bit 15 the table's component (0 luma, 1 chroma), bit 14
    ///     its class (0 DC, 1 AC), bits 8..11 the number of magnitude bits, bits 0..7 the symbol.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct Symbol
    {
        public ushort Kind;
        public ushort Magnitude;
    }

    private readonly ArrayPool<Symbol> _pool;
    private readonly JpegHuffmanBuilder _dcLuma;
    private readonly JpegHuffmanBuilder _acLuma;
    private readonly JpegHuffmanBuilder _dcChroma;
    private readonly JpegHuffmanBuilder _acChroma;
    private Symbol[]? _segment;
    private int _count;

    // The segments already filled, and how many symbols each holds. Rented as well, so an encode allocates nothing of its own once
    // the pools are warm; null until a second segment is needed, which a thumbnail's stream often is not.
    private Symbol[][]? _filled;
    private int[]? _filledCounts;
    private int _filledLength;

    public JpegCountingEmitter(ArrayPool<Symbol> pool, JpegHuffmanBuilder dcLuma, JpegHuffmanBuilder acLuma, JpegHuffmanBuilder dcChroma, JpegHuffmanBuilder acChroma)
    {
        _pool = pool;
        _dcLuma = dcLuma;
        _acLuma = acLuma;
        _dcChroma = dcChroma;
        _acChroma = acChroma;
        _segment = null;
        _count = 0;
        _filled = null;
        _filledCounts = null;
        _filledLength = 0;
    }

    public void Emit(ReadOnlySpan<short> block, ulong zigzagMask, ref int predictor, int component)
    {
        if (_segment is null || _count > SegmentLength - MostABlockAdds)
            NextSegment();

        var dc = component == 0 ? _dcLuma : _dcChroma;
        var ac = component == 0 ? _acLuma : _acChroma;
        var kindBase = component << 15;
        ref var zigzag = ref MemoryMarshal.GetArrayDataReference(ZigzagTransposed);
        ref var coefficients = ref MemoryMarshal.GetReference(block);
        ref var symbols = ref MemoryMarshal.GetArrayDataReference(_segment!);
        var count = _count;

        var dcValue = coefficients;
        var diff = dcValue - predictor;
        predictor = dcValue;
        var category = Category(diff);
        dc.Count(category);
        ref var entry = ref Unsafe.Add(ref symbols, count++);
        entry.Kind = (ushort)(kindBase | (category << 8) | category);
        entry.Magnitude = (ushort)Magnitude(diff, category);

        var acBase = kindBase | 0x4000;
        var remaining = zigzagMask >> 1; // bit k − 1 stands for zigzag position k
        var previous = 0;
        while (remaining != 0)
        {
            var k = System.Numerics.BitOperations.TrailingZeroCount(remaining) + 1;
            remaining &= remaining - 1;
            var run = k - previous - 1;
            previous = k;

            while (run > 15)
            {
                ac.Count(0xF0);
                ref var zrl = ref Unsafe.Add(ref symbols, count++);
                zrl.Kind = (ushort)(acBase | 0xF0);
                zrl.Magnitude = 0;
                run -= 16;
            }

            int value = Unsafe.Add(ref coefficients, Unsafe.Add(ref zigzag, k));
            var size = Category(value);
            var symbol = (run << 4) | size;
            ac.Count(symbol);
            ref var e = ref Unsafe.Add(ref symbols, count++);
            e.Kind = (ushort)(acBase | (size << 8) | symbol);
            e.Magnitude = (ushort)Magnitude(value, size);
        }

        if (previous < 63)
        {
            ac.Count(0x00);
            ref var eob = ref Unsafe.Add(ref symbols, count++);
            eob.Kind = (ushort)acBase;
            eob.Magnitude = 0;
        }

        _count = count;
    }

    /// <summary>The stream through the fitted tables, flattened as <see cref="JpegEncodingTable.Flatten" /> lays them out: one lookup and one append per symbol.</summary>
    public readonly void WriteStream(JpegBitWriter writer, ReadOnlySpan<uint> codes)
    {
        for (var i = 0; i < _filledLength; i++)
            WriteSegment(writer, codes, _filled![i], _filledCounts![i]);
        if (_segment is not null)
            WriteSegment(writer, codes, _segment, _count);
    }

    /// <summary>Every segment back to the pool, and the lists of them.</summary>
    public void Dispose()
    {
        for (var i = 0; i < _filledLength; i++)
            _pool.Return(_filled![i]);
        if (_filled is not null)
            ArrayPool<Symbol[]>.Shared.Return(_filled, clearArray: true);
        if (_filledCounts is not null)
            ArrayPool<int>.Shared.Return(_filledCounts);
        if (_segment is not null)
            _pool.Return(_segment);
        _filled = null;
        _filledCounts = null;
        _filledLength = 0;
        _segment = null;
        _count = 0;
    }

    private void NextSegment()
    {
        if (_segment is not null)
        {
            if (_filled is null || _filledLength == _filled.Length)
                GrowFilled();
            _filled![_filledLength] = _segment;
            _filledCounts![_filledLength] = _count;
            _filledLength++;
            _segment = null;
        }

        _segment = _pool.Rent(SegmentLength);
        _count = 0;
    }

    private void GrowFilled()
    {
        var length = _filled is null ? 16 : _filled.Length * 2;
        var filled = ArrayPool<Symbol[]>.Shared.Rent(length);
        var counts = ArrayPool<int>.Shared.Rent(length);
        if (_filled is not null)
        {
            _filled.AsSpan(0, _filledLength).CopyTo(filled);
            _filledCounts.AsSpan(0, _filledLength).CopyTo(counts);
            ArrayPool<Symbol[]>.Shared.Return(_filled, clearArray: true);
            ArrayPool<int>.Shared.Return(_filledCounts!);
        }

        _filled = filled;
        _filledCounts = counts;
    }

    private static void WriteSegment(JpegBitWriter writer, ReadOnlySpan<uint> codes, Symbol[] segment, int count)
    {
        ref var table = ref MemoryMarshal.GetReference(codes);
        ref var symbols = ref MemoryMarshal.GetArrayDataReference(segment);
        for (var i = 0; i < count; i++)
        {
            ref var entry = ref Unsafe.Add(ref symbols, i);
            var kind = entry.Kind;
            var code = Unsafe.Add(ref table, ((kind >> 6) & 0x300) | (kind & 0xFF));
            System.Diagnostics.Debug.Assert(code >> 16 != 0, "a symbol in the stream has no code");
            var size = (kind >> 8) & 15;
            // A code is at most 16 bits and a magnitude at most 11: the two fit one 32-bit append.
            writer.Write((int)(((code & 0xFFFF) << size) | entry.Magnitude), (int)(code >> 16) + size);
        }
    }
}
