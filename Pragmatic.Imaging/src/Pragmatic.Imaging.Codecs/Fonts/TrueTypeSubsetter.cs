using static Pragmatic.Imaging.Codecs.Fonts.BigEndian;

namespace Pragmatic.Imaging.Codecs.Fonts;

/// <summary>
///     Writes a TrueType font that holds only the glyphs a document used, renumbered: subset glyph i is
///     the original glyph <c>glyphs[i]</c>. The document's content streams address glyphs by subset id,
///     given out at first use, so the font and the pages agree without a second pass. The components of
///     a composite glyph come along, appended after the glyphs asked for, and the composite is rewritten
///     to point at them.
/// </summary>
/// <remarks>
///     Tables written: <c>head</c>, <c>hhea</c>, <c>maxp</c>, <c>hmtx</c>, <c>loca</c> (long offsets),
///     <c>glyf</c>, <c>post</c> (format 3, no names), and <c>cvt </c>, <c>fpgm</c>, <c>prep</c> when the font
///     has them (the hinting programs). No <c>cmap</c>: the PDF never maps characters through the font.
/// </remarks>
internal static class TrueTypeSubsetter
{
    private static readonly string[] CopiedTables = ["cvt ", "fpgm", "prep"];

    /// <param name="font">A font with TrueType outlines.</param>
    /// <param name="glyphs">The original ids in subset order; the first must be 0, the missing glyph.</param>
    public static byte[] Subset(TrueTypeFont font, IReadOnlyList<ushort> glyphs)
    {
        if (!font.HasGlyphOutlines)
            throw new FontFormatException("Only fonts with TrueType outlines can be subset.");
        if (glyphs.Count == 0 || glyphs[0] != 0)
            throw new ArgumentException("The subset must start with glyph 0.", nameof(glyphs));

        var order = new List<ushort>(glyphs.Count + 16);
        var index = new Dictionary<ushort, ushort>(glyphs.Count + 16);
        foreach (var glyph in glyphs)
        {
            if (glyph >= font.GlyphCount)
                throw new ArgumentOutOfRangeException(nameof(glyphs), glyph, "The glyph is not in the font.");
            if (index.TryAdd(glyph, (ushort)order.Count))
                order.Add(glyph);
            else if (index[glyph] != order.Count - 1 && glyph != 0)
                throw new ArgumentException($"Glyph {glyph} appears twice in the subset order.", nameof(glyphs));
        }

        // Composite glyphs reference others: close over the components, appended after the used glyphs.
        for (var i = 0; i < order.Count; i++)
        {
            foreach (var component in Components(font.GlyphData(order[i])))
            {
                if (component < font.GlyphCount && index.TryAdd(component, (ushort)order.Count))
                    order.Add(component);
            }
        }

        var count = order.Count;
        var glyf = new List<byte>();
        var loca = new byte[(count + 1) * 4];
        for (var g = 0; g < count; g++)
        {
            WriteU32(loca, g * 4, (uint)glyf.Count);
            var data = font.GlyphData(order[g]);
            if (data.Length >= 10 && I16(data, 0) < 0)
            {
                var rewritten = data.ToArray();
                RenumberComponents(rewritten, index);
                glyf.AddRange(rewritten);
            }
            else
            {
                glyf.AddRange(data);
            }

            while (glyf.Count % 4 != 0)
                glyf.Add(0);
        }

        WriteU32(loca, count * 4, (uint)glyf.Count);

        var hmtx = new byte[count * 4];
        for (var g = 0; g < count; g++)
        {
            WriteU16(hmtx, g * 4, font.AdvanceWidth(order[g]));
            WriteI16(hmtx, g * 4 + 2, font.LeftSideBearing(order[g]));
        }

        var head = font.Table("head").ToArray();
        WriteU32(head, 8, 0); // checkSumAdjustment, computed at the end
        WriteI16(head, 50, 1); // indexToLocFormat: long offsets

        var hhea = font.Table("hhea").ToArray();
        WriteU16(hhea, 34, (ushort)count); // numberOfHMetrics: one metric per glyph

        var maxp = font.Table("maxp").ToArray();
        WriteU16(maxp, 4, (ushort)count);

        var post = new byte[32];
        if (font.TryGetTable("post", out var originalPost) && originalPost.Length >= 32)
            originalPost[..32].CopyTo(post);
        WriteU32(post, 0, 0x00030000); // format 3: no glyph names

        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["head"] = head,
            ["hhea"] = hhea,
            ["maxp"] = maxp,
            ["hmtx"] = hmtx,
            ["loca"] = loca,
            ["glyf"] = [.. glyf],
            ["post"] = post,
        };
        foreach (var tag in CopiedTables)
        {
            if (font.TryGetTable(tag, out var table))
                tables[tag] = table.ToArray();
        }

        return Assemble(tables);
    }

    /// <summary>The glyph ids a composite glyph is built from; none for a simple glyph.</summary>
    internal static IEnumerable<ushort> Components(ReadOnlySpan<byte> glyph)
    {
        if (glyph.Length < 10 || I16(glyph, 0) >= 0)
            return [];

        var components = new List<ushort>();
        var offset = 10;
        while (offset + 4 <= glyph.Length)
        {
            var flags = U16(glyph, offset);
            components.Add(U16(glyph, offset + 2));
            offset = NextComponent(offset, flags);
            if ((flags & 0x0020) == 0)
                break; // MORE_COMPONENTS
        }

        return components;
    }

    /// <summary>Replaces each component's glyph id in a composite's data by its subset id.</summary>
    private static void RenumberComponents(byte[] glyph, Dictionary<ushort, ushort> index)
    {
        var offset = 10;
        while (offset + 4 <= glyph.Length)
        {
            var flags = U16(glyph, offset);
            var component = U16(glyph, offset + 2);
            WriteU16(glyph, offset + 2, index.TryGetValue(component, out var renumbered) ? renumbered : (ushort)0);
            offset = NextComponent(offset, flags);
            if ((flags & 0x0020) == 0)
                break;
        }
    }

    private static int NextComponent(int offset, int flags)
    {
        offset += 4;
        offset += (flags & 0x0001) != 0 ? 4 : 2; // ARG_1_AND_2_ARE_WORDS
        if ((flags & 0x0008) != 0)
            offset += 2; // WE_HAVE_A_SCALE
        else if ((flags & 0x0040) != 0)
            offset += 4; // WE_HAVE_AN_X_AND_Y_SCALE
        else if ((flags & 0x0080) != 0)
            offset += 8; // WE_HAVE_A_TWO_BY_TWO
        return offset;
    }

    /// <summary>The table directory and the tables, each 4-byte aligned, with checksums and the head adjustment.</summary>
    private static byte[] Assemble(SortedDictionary<string, byte[]> tables)
    {
        var count = tables.Count;
        var directoryLength = 12 + count * 16;
        var total = directoryLength;
        foreach (var table in tables.Values)
            total += Pad4(table.Length);

        var file = new byte[total];
        WriteU32(file, 0, 0x00010000);
        WriteU16(file, 4, (ushort)count);
        var entrySelector = 0;
        while ((2 << entrySelector) <= count)
            entrySelector++;
        var searchRange = (1 << entrySelector) * 16;
        WriteU16(file, 6, (ushort)searchRange);
        WriteU16(file, 8, (ushort)entrySelector);
        WriteU16(file, 10, (ushort)(count * 16 - searchRange));

        var record = 12;
        var offset = directoryLength;
        var headOffset = -1;
        foreach (var (tag, data) in tables)
        {
            for (var i = 0; i < 4; i++)
                file[record + i] = (byte)tag[i];
            data.CopyTo(file, offset);
            WriteU32(file, record + 4, Checksum(file.AsSpan(offset, Pad4(data.Length))));
            WriteU32(file, record + 8, (uint)offset);
            WriteU32(file, record + 12, (uint)data.Length);
            if (tag == "head")
                headOffset = offset;
            record += 16;
            offset += Pad4(data.Length);
        }

        if (headOffset >= 0)
            WriteU32(file, headOffset + 8, 0xB1B0AFBAu - Checksum(file));
        return file;
    }

    private static int Pad4(int length) => (length + 3) & ~3;

    private static uint Checksum(ReadOnlySpan<byte> data)
    {
        uint sum = 0;
        var i = 0;
        for (; i + 4 <= data.Length; i += 4)
            sum += U32(data, i);
        if (i < data.Length)
        {
            Span<byte> tail = stackalloc byte[4];
            data[i..].CopyTo(tail);
            sum += U32(tail, 0);
        }

        return sum;
    }
}
