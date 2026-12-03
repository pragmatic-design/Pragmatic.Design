using System.Text;
using static Pragmatic.Imaging.Codecs.Fonts.BigEndian;

namespace Pragmatic.Imaging.Codecs.Fonts;

// The character map and the names, read once when the font is parsed.
internal sealed partial class TrueTypeFont
{
    /// <summary>The best Unicode subtable: format 12 (full range) when there is one, format 4 otherwise.</summary>
    private Dictionary<int, ushort> ReadCmap()
    {
        var map = new Dictionary<int, ushort>();
        if (!TryGetTable("cmap", out var cmap))
            return map;

        var count = U16(cmap, 2);
        var format4 = -1;
        var format12 = -1;
        for (var i = 0; i < count; i++)
        {
            var record = 4 + i * 8;
            var platform = U16(cmap, record);
            var encoding = U16(cmap, record + 2);
            var offset = (int)U32(cmap, record + 4);
            if (offset + 4 > cmap.Length)
                continue;
            var format = U16(cmap, offset);
            var unicode = platform == 0 || (platform == 3 && encoding is 1 or 10);
            if (!unicode)
                continue;
            if (format == 12)
                format12 = offset;
            else if (format == 4 && format4 < 0)
                format4 = offset;
        }

        if (format12 >= 0)
            ReadCmapFormat12(cmap, format12, map);
        else if (format4 >= 0)
            ReadCmapFormat4(cmap, format4, map);
        return map;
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
