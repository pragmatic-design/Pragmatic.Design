using static Pragmatic.Imaging.Codecs.Fonts.BigEndian;

namespace Pragmatic.Imaging.Codecs.Fonts;

// Subsetting: the glyphs a document used, as a new CID-keyed CFF.
internal sealed partial class CffFont
{
    /// <summary>
    ///     A CID-keyed CFF with the glyphs <paramref name="glyphs" /> (original ids, in subset order,
    ///     the first being 0) as CIDs 0..n−1, every subroutine INDEX kept whole.
    /// </summary>
    public byte[] Subset(IReadOnlyList<ushort> glyphs)
    {
        if (glyphs.Count == 0 || glyphs[0] != 0)
            throw new ArgumentException("The subset must start with glyph 0.", nameof(glyphs));
        var data = _data.Span;
        var count = glyphs.Count;

        // Which FDs the subset uses, renumbered in order of first use.
        var fdMap = new Dictionary<int, int>();
        var fdOrder = new List<int>();
        var select = new byte[count];
        for (var i = 0; i < count; i++)
        {
            var glyph = glyphs[i];
            if (glyph >= GlyphCount)
                throw new ArgumentOutOfRangeException(nameof(glyphs), glyph, "The glyph is not in the font.");
            var fd = _fdSelect[glyph];
            if (!fdMap.TryGetValue(fd, out var mapped))
            {
                mapped = fdOrder.Count;
                fdMap[fd] = mapped;
                fdOrder.Add(fd);
            }

            select[i] = (byte)mapped;
        }

        // The pieces whose size does not depend on offsets.
        var charStrings = new List<byte[]>(count);
        for (var i = 0; i < count; i++)
        {
            var (start, end) = _charStrings[glyphs[i]];
            charStrings.Add(data[start..end].ToArray());
        }

        var charStringsIndex = EncodeIndex(charStrings);
        var charset = EncodeIdentityCharset(count);
        var fdSelect = new byte[1 + count];
        select.CopyTo(fdSelect, 1);

        // Private DICTs with their Subrs offset (the Subrs INDEX follows the DICT at once).
        var privateBlocks = new List<byte[]>(fdOrder.Count);
        var privateSizes = new List<int>(fdOrder.Count);
        foreach (var fd in fdOrder)
        {
            var original = _privates[Math.Min(fd, _privates.Length - 1)];
            var dict = original.Dict;
            if (original.Subrs.Length > 0)
            {
                // Subrs offset is relative to the Private DICT's start: its own size with the entry in it.
                var size = dict.Length + 5 + 1;
                dict = [.. dict, .. EncodeInt32(size), 19];
            }

            privateSizes.Add(dict.Length);
            privateBlocks.Add([.. dict, .. original.Subrs]);
        }

        // Layout: header, Name, Top DICT, Strings, Global Subrs, charset, FDSelect, CharStrings, FDArray, Privates.
        var header = new byte[] { 1, 0, 4, 4 };
        var name = data.Slice(_nameIndex.Offset, _nameIndex.Length).ToArray();
        var globalSubrs = data.Slice(_globalSubrs.Offset, _globalSubrs.Length).ToArray();

        // The strings, with "Adobe" and "Identity" added for the ROS a font that was not CID-keyed needs.
        var stringItems = new List<byte[]>(_strings.Count + 2);
        foreach (var (start, end) in _strings)
            stringItems.Add(data[start..end].ToArray());
        (int Registry, int Ordering)? ros = null;
        if (!IsCidKeyed)
        {
            ros = (391 + stringItems.Count, 391 + stringItems.Count + 1);
            stringItems.Add("Adobe"u8.ToArray());
            stringItems.Add("Identity"u8.ToArray());
        }

        var strings = EncodeIndex(stringItems);

        // The Top DICT's size is fixed by encoding every offset as a five-byte integer: the layout is computed once.
        var topDictLength = EncodeTopDict(0, 0, 0, 0, ros).Length;
        var topDictIndexLength = EncodeIndex([new byte[topDictLength]]).Length;
        var charsetOffset = header.Length + name.Length + topDictIndexLength + strings.Length + globalSubrs.Length;
        var fdSelectOffset = charsetOffset + charset.Length;
        var charStringsOffset = fdSelectOffset + fdSelect.Length;
        var fdArrayOffset = charStringsOffset + charStringsIndex.Length;

        // The FDArray: each FD's dict with its Private (size, offset); the privates follow the FDArray.
        var fontDicts = new List<byte[]>(fdOrder.Count);
        var fdArrayLength = EncodeIndex(fdOrder.Select((_, i) => EncodeFontDict(fdOrder[i], privateSizes[i], 0)).ToList()).Length;
        var privateOffset = fdArrayOffset + fdArrayLength;
        for (var i = 0; i < fdOrder.Count; i++)
        {
            fontDicts.Add(EncodeFontDict(fdOrder[i], privateSizes[i], privateOffset));
            privateOffset += privateBlocks[i].Length;
        }

        var fdArray = EncodeIndex(fontDicts);
        var topDict = EncodeIndex([EncodeTopDict(charsetOffset, fdSelectOffset, charStringsOffset, fdArrayOffset, ros)]);

        var output = new MemoryStream(privateOffset);
        output.Write(header);
        output.Write(name);
        output.Write(topDict);
        output.Write(strings);
        output.Write(globalSubrs);
        output.Write(charset);
        output.Write(fdSelect);
        output.Write(charStringsIndex);
        output.Write(fdArray);
        foreach (var block in privateBlocks)
            output.Write(block);
        return output.ToArray();
    }

    /// <summary>
    ///     The Top DICT: ROS first (the original's, or Adobe-Identity-0 through the strings added for it),
    ///     the original's entries that still apply, then CIDCount and the offsets.
    /// </summary>
    private byte[] EncodeTopDict(int charset, int fdSelect, int charStrings, int fdArray, (int Registry, int Ordering)? ros)
    {
        var entries = new List<(int Op, byte[] Operands)>();
        var original = _topDict.FirstOrDefault(e => e.Op == 0x0C1E);
        if (original.Operands is not null)
            entries.Add(original);
        else if (ros is { } sids)
            entries.Add((0x0C1E, [.. EncodeInt32(sids.Registry), .. EncodeInt32(sids.Ordering), .. EncodeInt32(0)]));

        foreach (var entry in _topDict)
        {
            // charset, Encoding, CharStrings, Private, ROS, FDArray, FDSelect, CIDCount: rewritten below or gone.
            if (entry.Op is 15 or 16 or 17 or 18 or 0x0C1E or 0x0C24 or 0x0C25 or 0x0C26)
                continue;
            entries.Add(entry);
        }

        entries.Add((0x0C26, EncodeInt32(GlyphCount))); // CIDCount: beyond every id the subset uses
        entries.Add((15, EncodeInt32(charset)));
        entries.Add((17, EncodeInt32(charStrings)));
        entries.Add((0x0C24, EncodeInt32(fdArray)));
        entries.Add((0x0C25, EncodeInt32(fdSelect)));
        return EncodeDict(entries);
    }

    private byte[] EncodeFontDict(int fd, int privateSize, int privateOffset)
    {
        var entries = new List<(int Op, byte[] Operands)>();
        if (fd < _fontDicts.Length)
            entries.AddRange(_fontDicts[fd]);
        entries.Add((18, [.. EncodeInt32(privateSize), .. EncodeInt32(privateOffset)]));
        return EncodeDict(entries);
    }

    private static byte[] EncodeDict(List<(int Op, byte[] Operands)> entries)
    {
        var output = new List<byte>();
        foreach (var (op, operands) in entries)
        {
            output.AddRange(operands);
            if (op >= 0x0C00)
            {
                output.Add(12);
                output.Add((byte)(op & 0xFF));
            }
            else
            {
                output.Add((byte)op);
            }
        }

        return [.. output];
    }

    private static byte[] EncodeInt32(int value) => [29, (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    /// <summary>An INDEX with four-byte offsets (the size is then independent of the content).</summary>
    private static byte[] EncodeIndex(IReadOnlyList<byte[]> items)
    {
        if (items.Count == 0)
            return [0, 0];
        var total = 0;
        foreach (var item in items)
            total += item.Length;
        var output = new byte[2 + 1 + (items.Count + 1) * 4 + total];
        WriteU16(output, 0, (ushort)items.Count);
        output[2] = 4;
        var offset = 1;
        var position = 3;
        WriteU32(output, position, (uint)offset);
        position += 4;
        var dataAt = 3 + (items.Count + 1) * 4;
        foreach (var item in items)
        {
            item.CopyTo(output, dataAt + offset - 1);
            offset += item.Length;
            WriteU32(output, position, (uint)offset);
            position += 4;
        }

        return output;
    }

    /// <summary>Charset format 2: glyph i is CID i, one range from 1 to n−1.</summary>
    private static byte[] EncodeIdentityCharset(int count)
    {
        if (count <= 1)
            return [2];
        var charset = new byte[5];
        charset[0] = 2;
        WriteU16(charset, 1, 1); // first CID
        WriteU16(charset, 3, (ushort)(count - 2)); // nLeft
        return charset;
    }
}
