using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     A Huffman table of T.88 Annex B, standard or read from a table segment, with its prefix codes assigned as B.3
///     assigns them: by prefix length, then in the order of the lines.
/// </summary>
internal sealed class Jbig2HuffmanTable
{
    private const int MostPrefixBits = 32;

    private readonly Jbig2HuffmanLine[] _lines;
    private readonly int[] _firstCode;
    private readonly int[] _count;
    private readonly int[][] _byLength;

    public Jbig2HuffmanTable(IReadOnlyList<Jbig2HuffmanLine> lines)
    {
        _lines = [.. lines];
        var longest = 0;
        foreach (var line in _lines)
        {
            if (line.PrefixLength is < 0 or > MostPrefixBits || line.RangeLength is < 0 or > 32)
                throw new ImageDecodeException($"JBIG2: a Huffman table has a line of {line.PrefixLength} prefix and {line.RangeLength} range bits.");
            longest = Math.Max(longest, line.PrefixLength);
        }

        _count = new int[longest + 1];
        foreach (var line in _lines)
        {
            if (line.PrefixLength > 0)
                _count[line.PrefixLength]++;
        }

        // B.3: FIRSTCODE of a length follows the codes of the length below, shifted once.
        _firstCode = new int[longest + 1];
        _byLength = new int[longest + 1][];
        long first = 0;
        for (var length = 1; length <= longest; length++)
        {
            first = (first + _count[length - 1]) << 1;
            if (first + _count[length] > 1L << length)
                throw new ImageDecodeException("JBIG2: a Huffman table has more codes than its prefix lengths can hold.");
            _firstCode[length] = (int)first;
            _byLength[length] = new int[_count[length]];
            var next = 0;
            for (var i = 0; i < _lines.Length; i++)
            {
                if (_lines[i].PrefixLength == length)
                    _byLength[length][next++] = i;
            }
        }
    }

    /// <summary>Whether the table has an out-of-band line, which a list such as a height class's widths ends with.</summary>
    public bool HasOutOfBand => _lines.Any(line => line is { Kind: Jbig2HuffmanLineKind.OutOfBand, PrefixLength: > 0 });

    /// <summary>The next value, or false for the out-of-band value.</summary>
    public bool TryDecode(Jbig2BitReader reader, out int value)
    {
        var code = 0L;
        for (var length = 1; length < _firstCode.Length; length++)
        {
            code = (code << 1) | (uint)reader.ReadBit();
            var index = code - _firstCode[length];
            if (index < 0 || index >= _count[length])
                continue;

            var line = _lines[_byLength[length][index]];
            long bits = line.RangeLength == 0 ? 0 : reader.ReadBits(line.RangeLength);
            if (reader.Overrun)
                throw new ImageDecodeException("JBIG2: Huffman-coded data ends in the middle of a value.");
            long decoded = line.Kind switch
            {
                Jbig2HuffmanLineKind.OutOfBand => 0,
                Jbig2HuffmanLineKind.Lower => line.RangeLow - bits,
                _ => line.RangeLow + bits,
            };
            if (line.Kind == Jbig2HuffmanLineKind.OutOfBand)
            {
                value = 0;
                return false;
            }

            if (decoded is < int.MinValue or > int.MaxValue)
                throw new ImageDecodeException($"JBIG2: a Huffman-coded value of {decoded} is out of range.");
            value = (int)decoded;
            return true;
        }

        throw new ImageDecodeException(reader.Overrun
            ? "JBIG2: Huffman-coded data ends in the middle of a value."
            : "JBIG2: Huffman-coded data has a code its table does not have.");
    }

    /// <summary>The next value, where the out-of-band value is not allowed.</summary>
    public int Decode(Jbig2BitReader reader, string what) =>
        TryDecode(reader, out var value) ? value : throw new ImageDecodeException($"JBIG2: {what} is out of band.");

    /// <summary>The table a table segment codes (7.4.13, B.2).</summary>
    public static Jbig2HuffmanTable Read(ReadOnlyMemory<byte> data)
    {
        var span = data.Span;
        if (span.Length < 9)
            throw new ImageDecodeException("JBIG2: a table segment is cut short.");
        var flags = span[0];
        var outOfBand = (flags & 1) != 0;
        var prefixBits = ((flags >> 1) & 7) + 1;
        var rangeBits = ((flags >> 4) & 7) + 1;
        var low = BinaryPrimitives.ReadInt32BigEndian(span[1..]);
        var high = BinaryPrimitives.ReadInt32BigEndian(span[5..]);
        if (high <= low)
            throw new ImageDecodeException($"JBIG2: a table segment's range runs from {low} to {high}.");

        var reader = new Jbig2BitReader(data[9..]);
        var lines = new List<Jbig2HuffmanLine>();
        long current = low;
        while (current < high)
        {
            var prefix = (int)reader.ReadBits(prefixBits);
            var range = (int)reader.ReadBits(rangeBits);
            if (range > 31)
                throw new ImageDecodeException($"JBIG2: a table segment has a line of {range} range bits.");
            lines.Add(new Jbig2HuffmanLine(prefix, range, (int)current));
            current += 1L << range;
            if (reader.Overrun)
                throw new ImageDecodeException("JBIG2: a table segment is cut short in its lines.");
        }

        lines.Add(Jbig2HuffmanLine.Lower((int)reader.ReadBits(prefixBits), low - 1));
        lines.Add(Jbig2HuffmanLine.Upper((int)reader.ReadBits(prefixBits), high));
        if (outOfBand)
            lines.Add(Jbig2HuffmanLine.OutOfBand((int)reader.ReadBits(prefixBits)));
        if (reader.Overrun)
            throw new ImageDecodeException("JBIG2: a table segment is cut short in its last lines.");
        return new Jbig2HuffmanTable(lines);
    }
}
