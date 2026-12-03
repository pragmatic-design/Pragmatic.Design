using static Pragmatic.Imaging.Codecs.Fonts.BigEndian;

namespace Pragmatic.Imaging.Codecs.Fonts;

/// <summary>
///     A Compact Font Format program (Adobe TN #5176) as an OpenType <c>CFF </c> table holds it: the
///     INDEX structures, the Top and Private DICTs, the charset and, for CID-keyed fonts, the FDArray
///     and FDSelect. Parsed for subsetting: the glyphs a document used are written into a new,
///     CID-keyed CFF whose CIDs are the subset ids, with every subroutine INDEX carried over whole so
///     the charstrings need no rewriting.
/// </summary>
internal sealed partial class CffFont
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly (int Start, int End)[] _charStrings;
    private readonly List<(int Op, byte[] Operands)> _topDict;
    private readonly (int Offset, int Length) _nameIndex;
    private readonly List<(int Start, int End)> _strings;
    private readonly (int Offset, int Length) _globalSubrs;
    private readonly PrivateDict[] _privates; // one, or one per FD for a CID-keyed font
    private readonly byte[] _fdSelect; // glyph → FD index (all zero for a non-CID font)
    private readonly List<(int Op, byte[] Operands)>[] _fontDicts; // the FDArray's dicts without their Private entry

    /// <summary>A Private DICT's bytes without its Subrs entry, and its local subroutine INDEX bytes (empty when none).</summary>
    private sealed record PrivateDict(byte[] Dict, byte[] Subrs);

    private CffFont(ReadOnlyMemory<byte> data)
    {
        _data = data;
        var span = data.Span;
        if (span.Length < 4 || span[0] != 1)
            throw new FontFormatException("Not a CFF version 1 font program.");
        int position = span[2]; // hdrSize
        _nameIndex = ReadIndexRange(span, ref position);
        var topDicts = ReadIndex(span, ref position);
        if (topDicts.Count != 1)
            throw new FontFormatException("The CFF holds no single Top DICT.");
        _strings = ReadIndex(span, ref position);
        _globalSubrs = ReadIndexRange(span, ref position);

        _topDict = ParseDict(span.Slice(topDicts[0].Start, topDicts[0].End - topDicts[0].Start));
        if (Operand(_topDict, 0x0C06) is { } charstringType && charstringType != 2)
            throw new FontFormatException("Only Type 2 charstrings are supported.");
        var charStringsOffset = (int)(Operand(_topDict, 17) ?? throw new FontFormatException("The Top DICT names no CharStrings."));
        var charStringsPosition = charStringsOffset;
        _charStrings = ReadIndex(span, ref charStringsPosition).ToArray();
        GlyphCount = _charStrings.Length;

        IsCidKeyed = _topDict.Any(e => e.Op == 0x0C1E);
        if (IsCidKeyed)
        {
            var fdArrayOffset = (int)(Operand(_topDict, 0x0C24) ?? throw new FontFormatException("A CID-keyed CFF without FDArray."));
            var fdSelectOffset = (int)(Operand(_topDict, 0x0C25) ?? throw new FontFormatException("A CID-keyed CFF without FDSelect."));
            var fdPosition = fdArrayOffset;
            var fontDicts = ReadIndex(span, ref fdPosition);
            _fontDicts = new List<(int, byte[])>[fontDicts.Count];
            _privates = new PrivateDict[fontDicts.Count];
            for (var i = 0; i < fontDicts.Count; i++)
            {
                var dict = ParseDict(span.Slice(fontDicts[i].Start, fontDicts[i].End - fontDicts[i].Start));
                _privates[i] = ReadPrivate(span, dict);
                dict.RemoveAll(e => e.Op == 18);
                _fontDicts[i] = dict;
            }

            _fdSelect = ReadFdSelect(span, fdSelectOffset, GlyphCount);
        }
        else
        {
            _fontDicts = [];
            _privates = [ReadPrivate(span, _topDict)];
            _fdSelect = new byte[GlyphCount];
        }
    }

    public static CffFont Parse(ReadOnlyMemory<byte> data) => new(data);

    public int GlyphCount { get; }

    public bool IsCidKeyed { get; }

    // Reading

    private static (int Offset, int Length) ReadIndexRange(ReadOnlySpan<byte> data, ref int position)
    {
        var start = position;
        ReadIndex(data, ref position);
        return (start, position - start);
    }

    /// <summary>The items of an INDEX at <paramref name="position" />, as (start, end) into the data; the position moves past it.</summary>
    private static List<(int Start, int End)> ReadIndex(ReadOnlySpan<byte> data, ref int position)
    {
        if (position + 2 > data.Length)
            throw new FontFormatException("A CFF INDEX lies outside the data.");
        int count = U16(data, position);
        position += 2;
        var items = new List<(int, int)>(count);
        if (count == 0)
            return items;
        var offSize = data[position++];
        if (offSize is < 1 or > 4)
            throw new FontFormatException("A CFF INDEX has an impossible offset size.");
        var offsets = position;
        var dataStart = offsets + (count + 1) * offSize - 1;
        for (var i = 0; i < count; i++)
        {
            var start = dataStart + Offset(data, offsets + i * offSize, offSize);
            var end = dataStart + Offset(data, offsets + (i + 1) * offSize, offSize);
            if (start > end || end > data.Length)
                throw new FontFormatException("A CFF INDEX item lies outside the data.");
            items.Add((start, end));
        }

        position = dataStart + Offset(data, offsets + count * offSize, offSize);
        return items;

        static int Offset(ReadOnlySpan<byte> data, int at, int size)
        {
            var value = 0;
            for (var i = 0; i < size; i++)
                value = (value << 8) | data[at + i];
            return value;
        }
    }

    /// <summary>A DICT as (operator, raw operand bytes) pairs; two-byte operators are 0x0Cxx.</summary>
    private static List<(int Op, byte[] Operands)> ParseDict(ReadOnlySpan<byte> dict)
    {
        var entries = new List<(int, byte[])>();
        var operandStart = 0;
        var i = 0;
        while (i < dict.Length)
        {
            var b = dict[i];
            if (b <= 21)
            {
                var op = b == 12 ? 0x0C00 | dict[i + 1] : b;
                var length = b == 12 ? 2 : 1;
                entries.Add((op, dict[operandStart..i].ToArray()));
                i += length;
                operandStart = i;
            }
            else if (b == 28)
            {
                i += 3;
            }
            else if (b == 29)
            {
                i += 5;
            }
            else if (b == 30)
            {
                // A real: nibbles until 0xF.
                i++;
                while (i < dict.Length && (dict[i] & 0x0F) != 0x0F && (dict[i] >> 4) != 0x0F)
                    i++;
                i++;
            }
            else if (b is >= 32 and <= 246)
            {
                i++;
            }
            else if (b is >= 247 and <= 254)
            {
                i += 2;
            }
            else
            {
                throw new FontFormatException("An unknown byte in a CFF DICT.");
            }
        }

        return entries;
    }

    /// <summary>The last integer operand of an operator, or null when the DICT lacks it.</summary>
    private static double? Operand(List<(int Op, byte[] Operands)> dict, int op)
    {
        foreach (var (o, operands) in dict)
        {
            if (o != op)
                continue;
            var values = DecodeOperands(operands);
            return values.Count > 0 ? values[^1] : null;
        }

        return null;
    }

    private static List<double> DecodeOperands(ReadOnlySpan<byte> operands)
    {
        var values = new List<double>(2);
        var i = 0;
        while (i < operands.Length)
        {
            var b = operands[i];
            if (b == 28)
            {
                values.Add((short)((operands[i + 1] << 8) | operands[i + 2]));
                i += 3;
            }
            else if (b == 29)
            {
                values.Add((int)((operands[i + 1] << 24) | (operands[i + 2] << 16) | (operands[i + 3] << 8) | operands[i + 4]));
                i += 5;
            }
            else if (b == 30)
            {
                var text = new System.Text.StringBuilder();
                i++;
                var done = false;
                while (i < operands.Length && !done)
                {
                    foreach (var nibble in new[] { operands[i] >> 4, operands[i] & 0x0F })
                    {
                        if (nibble == 0x0F)
                        {
                            done = true;
                            break;
                        }

                        text.Append(nibble switch { <= 9 => (char)('0' + nibble), 0x0A => '.', 0x0B => 'E', 0x0C => "E-"[0], 0x0E => '-', _ => ' ' });
                        if (nibble == 0x0C)
                            text.Append('-');
                    }

                    i++;
                }

                values.Add(double.TryParse(text.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var real) ? real : 0);
            }
            else if (b is >= 32 and <= 246)
            {
                values.Add(b - 139);
                i++;
            }
            else if (b is >= 247 and <= 250)
            {
                values.Add((b - 247) * 256 + operands[i + 1] + 108);
                i += 2;
            }
            else if (b is >= 251 and <= 254)
            {
                values.Add(-(b - 251) * 256 - operands[i + 1] - 108);
                i += 2;
            }
            else
            {
                break;
            }
        }

        return values;
    }

    private static PrivateDict ReadPrivate(ReadOnlySpan<byte> data, List<(int Op, byte[] Operands)> dict)
    {
        var entry = dict.FirstOrDefault(e => e.Op == 18);
        if (entry.Operands is null)
            return new PrivateDict([], []);
        var values = DecodeOperands(entry.Operands);
        if (values.Count < 2)
            throw new FontFormatException("A Private DICT entry without size and offset.");
        var size = (int)values[0];
        var offset = (int)values[1];
        if (offset < 0 || size < 0 || offset + size > data.Length)
            throw new FontFormatException("A Private DICT lies outside the data.");
        var privateDict = ParseDict(data.Slice(offset, size));
        var subrs = Array.Empty<byte>();
        if (Operand(privateDict, 19) is { } subrsOffset)
        {
            var position = offset + (int)subrsOffset;
            var start = position;
            ReadIndex(data, ref position);
            subrs = data[start..position].ToArray();
        }

        privateDict.RemoveAll(e => e.Op == 19);
        return new PrivateDict(EncodeDict(privateDict), subrs);
    }

    private static byte[] ReadFdSelect(ReadOnlySpan<byte> data, int offset, int glyphCount)
    {
        var select = new byte[glyphCount];
        var format = data[offset];
        if (format == 0)
        {
            data.Slice(offset + 1, glyphCount).CopyTo(select);
        }
        else if (format == 3)
        {
            int ranges = U16(data, offset + 1);
            var at = offset + 3;
            var sentinel = U16(data, at + ranges * 3);
            for (var r = 0; r < ranges; r++, at += 3)
            {
                int first = U16(data, at);
                var fd = data[at + 2];
                int next = r + 1 < ranges ? U16(data, at + 3) : sentinel;
                for (var g = first; g < next && g < glyphCount; g++)
                    select[g] = fd;
            }
        }
        else
        {
            throw new FontFormatException($"FDSelect format {format} is unknown.");
        }

        return select;
    }
}
