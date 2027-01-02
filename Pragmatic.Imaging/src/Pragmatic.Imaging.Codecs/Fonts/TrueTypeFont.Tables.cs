using System.Text;
using static Pragmatic.Imaging.Codecs.Fonts.BigEndian;

namespace Pragmatic.Imaging.Codecs.Fonts;

// The character map and the names, read once when the font is parsed.
internal sealed partial class TrueTypeFont
{
    /// <summary>
    ///     The best Unicode subtable: format 12 (full range) when there is one, format 4 otherwise, and failing both the
    ///     first in format 0 or 6, which a small subset font may carry as its only Unicode map.
    /// </summary>
    private Dictionary<int, ushort> ReadCmap()
    {
        var map = new Dictionary<int, ushort>();
        if (!TryGetTable("cmap", out var cmap))
            return map;

        var count = U16(cmap, 2);
        var format4 = -1;
        var format12 = -1;
        var small = -1;
        for (var i = 0; i < count; i++)
        {
            var record = 4 + i * 8;
            var platform = U16(cmap, record);
            var encoding = U16(cmap, record + 2);
            var subtable = U32(cmap, record + 4); // unsigned: past 2 GB it would turn negative as an int
            if ((long)subtable + 4 > cmap.Length)
                continue;
            var offset = (int)subtable;
            var format = U16(cmap, offset);
            var unicode = platform == 0 || (platform == 3 && encoding is 1 or 10);
            if (!unicode)
                continue;
            if (format == 12)
                format12 = offset;
            else if (format == 4 && format4 < 0)
                format4 = offset;
            else if (format is 0 or 6 && small < 0 && (long)subtable + 6 <= cmap.Length)
                small = offset;
        }

        if (format12 >= 0)
            ReadCmapFormat12(cmap, format12, map);
        else if (format4 >= 0)
            ReadCmapFormat4(cmap, format4, map);
        else if (small >= 0)
            ReadSubtableAt(cmap, small, map);
        return map;
    }

    private Dictionary<(int Platform, int Encoding), Dictionary<int, ushort>?>? _subtables;

    /// <summary>True when the font has a Unicode character map (platform 0, or Windows encodings 1 and 10).</summary>
    public bool HasUnicodeCmap => _cmap.Count > 0;

    /// <summary>
    ///     The glyph a code maps to in the cmap subtable of one platform and encoding, (3, 0) for a symbol font or (1, 0) for
    ///     Mac Roman, as a PDF reads a simple TrueType font (ISO 32000-1 §9.6.6.4): -1 when the font has no such subtable, 0
    ///     when it has one that leaves the code unmapped. Formats 0, 4, 6 and 12 are read.
    /// </summary>
    public int GlyphIdInSubtable(int platform, int encoding, int code)
    {
        _subtables ??= [];
        if (!_subtables.TryGetValue((platform, encoding), out var map))
            _subtables[(platform, encoding)] = map = ReadSubtable(platform, encoding);
        if (map is null)
            return -1;
        return map.TryGetValue(code, out var glyph) ? glyph : 0;
    }

    private Dictionary<int, ushort>? ReadSubtable(int platform, int encoding)
    {
        if (!TryGetTable("cmap", out var cmap) || cmap.Length < 4)
            return null;
        var count = U16(cmap, 2);
        for (var i = 0; i < count && 4 + i * 8 + 8 <= cmap.Length; i++)
        {
            var record = 4 + i * 8;
            if (U16(cmap, record) != platform || U16(cmap, record + 2) != encoding)
                continue;
            var subtable = U32(cmap, record + 4);
            if ((long)subtable + 6 > cmap.Length)
                return null;
            var map = new Dictionary<int, ushort>();
            ReadSubtableAt(cmap, (int)subtable, map);
            return map;
        }

        return null;
    }

    // The subtable at `offset`, in format 0, 4, 6 or 12; another format leaves the map empty.
    private static void ReadSubtableAt(ReadOnlySpan<byte> cmap, int offset, Dictionary<int, ushort> map)
    {
        switch (U16(cmap, offset))
        {
            case 0:
                for (var c = 0; c < 256 && offset + 6 + c < cmap.Length; c++)
                {
                    if (cmap[offset + 6 + c] != 0)
                        map[c] = cmap[offset + 6 + c];
                }

                break;
            case 4:
                ReadCmapFormat4(cmap, offset, map);
                break;
            case 6:
                int first = U16(cmap, offset + 6), entries = U16(cmap, offset + 8);
                for (var e = 0; e < entries && offset + 10 + e * 2 + 2 <= cmap.Length; e++)
                {
                    if (U16(cmap, offset + 10 + e * 2) is var glyph and not 0)
                        map[first + e] = glyph;
                }

                break;
            case 12:
                ReadCmapFormat12(cmap, offset, map);
                break;
        }
    }

    private static void ReadCmapFormat4(ReadOnlySpan<byte> cmap, int offset, Dictionary<int, ushort> map)
    {
        var segCountX2 = U16(cmap, offset + 6);
        var segCount = segCountX2 / 2;
        var endCodes = offset + 14;
        var startCodes = endCodes + segCountX2 + 2;
        var idDeltas = startCodes + segCountX2;
        var idRangeOffsets = idDeltas + segCountX2;
        for (var s = 0; s < segCount; s++)
        {
            var end = U16(cmap, endCodes + s * 2);
            var start = U16(cmap, startCodes + s * 2);
            var delta = U16(cmap, idDeltas + s * 2);
            var rangeOffset = U16(cmap, idRangeOffsets + s * 2);
            if (start > end || start == 0xFFFF)
                continue;
            for (var c = start; c <= end; c++)
            {
                ushort glyph;
                if (rangeOffset == 0)
                {
                    glyph = (ushort)(c + delta);
                }
                else
                {
                    var address = idRangeOffsets + s * 2 + rangeOffset + (c - start) * 2;
                    if (address + 2 > cmap.Length)
                        continue;
                    glyph = U16(cmap, address);
                    if (glyph != 0)
                        glyph = (ushort)(glyph + delta);
                }

                if (glyph != 0)
                    map[c] = glyph;
            }
        }
    }

    private static void ReadCmapFormat12(ReadOnlySpan<byte> cmap, int offset, Dictionary<int, ushort> map)
    {
        var groups = (int)U32(cmap, offset + 12);
        var record = offset + 16;
        for (var g = 0; g < groups && record + 12 <= cmap.Length; g++, record += 12)
        {
            var start = (int)U32(cmap, record);
            var end = (int)U32(cmap, record + 4);
            var glyph = (int)U32(cmap, record + 8);
            if (end - start > 0xFFFF)
                continue; // a group that large is a broken table
            for (var c = start; c <= end; c++)
            {
                var id = glyph + (c - start);
                if (id is > 0 and <= 0xFFFF)
                    map[c] = (ushort)id;
            }
        }
    }

    private (string Family, string Subfamily, string Full, string PostScript) ReadNames()
    {
        string? family = null, subfamily = null, full = null, postScript = null, typoFamily = null, typoSubfamily = null;
        if (TryGetTable("name", out var name))
        {
            var count = U16(name, 2);
            var stringsOffset = U16(name, 4);
            for (var i = 0; i < count; i++)
            {
                var record = 6 + i * 12;
                if (record + 12 > name.Length)
                    break;
                var platform = U16(name, record);
                var encoding = U16(name, record + 2);
                var language = U16(name, record + 4);
                var nameId = U16(name, record + 6);
                var length = U16(name, record + 8);
                var offset = U16(name, record + 10);
                var start = stringsOffset + offset;
                if (start + length > name.Length)
                    continue;

                string? value = null;
                if (platform == 3 && encoding is 1 or 10)
                    value = Encoding.BigEndianUnicode.GetString(name.Slice(start, length));
                else if (platform == 1 && encoding == 0)
                    value = Encoding.Latin1.GetString(name.Slice(start, length));
                else if (platform == 0)
                    value = Encoding.BigEndianUnicode.GetString(name.Slice(start, length));
                if (value is null)
                    continue;

                // Windows English wins over anything read before; a Mac or Unicode name fills a gap only.
                var preferred = platform == 3 && language == 0x409;
                switch (nameId)
                {
                    case 1: Keep(ref family, value, preferred); break;
                    case 2: Keep(ref subfamily, value, preferred); break;
                    case 4: Keep(ref full, value, preferred); break;
                    case 6: Keep(ref postScript, value, preferred); break;
                    case 16: Keep(ref typoFamily, value, preferred); break;
                    case 17: Keep(ref typoSubfamily, value, preferred); break;
                }
            }
        }

        return (typoFamily ?? family ?? "Unknown", typoSubfamily ?? subfamily ?? "Regular", full ?? family ?? "Unknown", postScript ?? "Unknown");

        static void Keep(ref string? slot, string value, bool preferred)
        {
            if (slot is null || preferred)
                slot = value;
        }
    }
}
