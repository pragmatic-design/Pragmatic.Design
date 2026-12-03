using static Pragmatic.Imaging.Codecs.Fonts.BigEndian;

namespace Pragmatic.Imaging.Codecs.Fonts;

/// <summary>
///     Pair kerning from the font's <c>GPOS</c> table (the <c>kern</c> feature's PairPos lookups, formats
///     1 and 2, through extension lookups too), or from the legacy <c>kern</c> table when there is no
///     GPOS kerning. Noto Sans and Segoe UI, the first fonts of the fallback list, kern only through GPOS.
/// </summary>
/// <remarks>
///     This is kerning, not shaping: the horizontal adjustment between two glyphs of the Latin script's
///     default language system. Ligatures, marks and complex scripts come with GSUB and a shaping engine
///     in a later phase.
/// </remarks>
internal sealed class GposKerning
{
    private readonly ReadOnlyMemory<byte> _table;
    private readonly int[][] _lookups; // per lookup, the subtable offsets of PairPos subtables (type 2), already through extensions
    private readonly KernTable? _kern;

    private GposKerning(ReadOnlyMemory<byte> table, int[][] lookups, KernTable? kern)
    {
        _table = table;
        _lookups = lookups;
        _kern = kern;
    }

    public static GposKerning? TryLoad(TrueTypeFont font)
    {
        if (font.TryGetTableRange("GPOS", out var gposOffset, out var gposLength))
        {
            var gpos = font.Data.Slice(gposOffset, gposLength);
            var lookups = FindKernLookups(gpos.Span);
            if (lookups.Length > 0)
                return new GposKerning(gpos, lookups, null);
        }

        if (font.TryGetTableRange("kern", out var kernOffset, out var kernLength))
        {
            var table = KernTable.TryParse(font.Data.Slice(kernOffset, kernLength));
            if (table is not null)
                return new GposKerning(default, [], table);
        }

        return null;
    }

    public int Lookup(ushort left, ushort right)
    {
        if (_kern is not null)
            return _kern.Lookup(left, right);

        var gpos = _table.Span;
        var total = 0;
        foreach (var subtables in _lookups)
        {
            foreach (var subtable in subtables)
            {
                if (TryPairAdjustment(gpos, subtable, left, right, out var adjustment))
                {
                    total += adjustment;
                    break; // within one lookup the first subtable that covers the pair decides
                }
            }
        }

        return total;
    }

    /// <summary>The PairPos subtables of the lookups the <c>kern</c> feature names for Latin (or the default script).</summary>
    private static int[][] FindKernLookups(ReadOnlySpan<byte> gpos)
    {
        var scriptList = U16(gpos, 4);
        var featureList = U16(gpos, 6);
        var lookupList = U16(gpos, 8);

        var langSys = FindLangSys(gpos, scriptList);
        if (langSys < 0)
            return [];

        var featureIndices = new List<int>();
        var required = U16(gpos, langSys + 2);
        if (required != 0xFFFF)
            featureIndices.Add(required);
        var featureCount = U16(gpos, langSys + 4);
        for (var i = 0; i < featureCount; i++)
            featureIndices.Add(U16(gpos, langSys + 6 + i * 2));

        var lookupIndices = new SortedSet<int>();
        var featureRecordCount = U16(gpos, featureList);
        foreach (var index in featureIndices)
        {
            if (index >= featureRecordCount)
                continue;
            var record = featureList + 2 + index * 6;
            if (Tag(gpos, record) != "kern")
                continue;
            var feature = featureList + U16(gpos, record + 4);
            var count = U16(gpos, feature + 2);
            for (var i = 0; i < count; i++)
                lookupIndices.Add(U16(gpos, feature + 4 + i * 2));
        }

        var lookupCount = U16(gpos, lookupList);
        var result = new List<int[]>();
        foreach (var index in lookupIndices)
        {
            if (index >= lookupCount)
                continue;
            var lookup = lookupList + U16(gpos, lookupList + 2 + index * 2);
            var type = U16(gpos, lookup);
            var subtableCount = U16(gpos, lookup + 4);
            var subtables = new List<int>();
            for (var s = 0; s < subtableCount; s++)
            {
                var subtable = lookup + U16(gpos, lookup + 6 + s * 2);
                var effectiveType = type;
                if (type == 9)
                {
                    // Extension: the real subtable sits at a 32-bit offset from the extension record.
                    effectiveType = U16(gpos, subtable + 2);
                    subtable += (int)U32(gpos, subtable + 4);
                }

                if (effectiveType == 2)
                    subtables.Add(subtable);
            }

            if (subtables.Count > 0)
                result.Add([.. subtables]);
        }

        return [.. result];
    }

    private static int FindLangSys(ReadOnlySpan<byte> gpos, int scriptList)
    {
        var count = U16(gpos, scriptList);
        var latin = -1;
        var dflt = -1;
        var first = -1;
        for (var i = 0; i < count; i++)
        {
            var record = scriptList + 2 + i * 6;
            var tag = Tag(gpos, record);
            var script = scriptList + U16(gpos, record + 4);
            if (tag == "latn")
                latin = script;
            else if (tag == "DFLT")
                dflt = script;
            if (first < 0)
                first = script;
        }

        var chosen = latin >= 0 ? latin : dflt >= 0 ? dflt : first;
        if (chosen < 0)
            return -1;
        var defaultLangSys = U16(gpos, chosen);
        if (defaultLangSys != 0)
            return chosen + defaultLangSys;
        var langSysCount = U16(gpos, chosen + 2);
        return langSysCount > 0 ? chosen + U16(gpos, chosen + 4 + 4) : -1;
    }

    private static bool TryPairAdjustment(ReadOnlySpan<byte> gpos, int subtable, ushort left, ushort right, out int adjustment)
    {
        adjustment = 0;
        var format = U16(gpos, subtable);
        var coverage = subtable + U16(gpos, subtable + 2);
        var coverageIndex = CoverageIndex(gpos, coverage, left);
        if (coverageIndex < 0)
            return false;

        var valueFormat1 = U16(gpos, subtable + 4);
        var valueFormat2 = U16(gpos, subtable + 6);
        var size1 = ValueRecordSize(valueFormat1);
        var size2 = ValueRecordSize(valueFormat2);

        if (format == 1)
        {
            var pairSetCount = U16(gpos, subtable + 8);
            if (coverageIndex >= pairSetCount)
                return false;
            var pairSet = subtable + U16(gpos, subtable + 10 + coverageIndex * 2);
            var pairCount = U16(gpos, pairSet);
            var recordSize = 2 + size1 + size2;
            var lo = 0;
            var hi = pairCount - 1;
            while (lo <= hi)
            {
                var mid = (lo + hi) >> 1;
                var record = pairSet + 2 + mid * recordSize;
                var second = U16(gpos, record);
                if (second == right)
                {
                    adjustment = XAdvance(gpos, record + 2, valueFormat1);
                    return true;
                }

                if (second < right)
                    lo = mid + 1;
                else
                    hi = mid - 1;
            }

            // Covered but no pair: this subtable does not apply, the next may (as HarfBuzz reads it).
            return false;
        }

        if (format == 2)
        {
            var class1 = ClassOf(gpos, subtable + U16(gpos, subtable + 8), left);
            var class2 = ClassOf(gpos, subtable + U16(gpos, subtable + 10), right);
            var class1Count = U16(gpos, subtable + 12);
            var class2Count = U16(gpos, subtable + 14);
            if (class1 >= class1Count || class2 >= class2Count)
                return true;
            var record = subtable + 16 + (class1 * class2Count + class2) * (size1 + size2);
            adjustment = XAdvance(gpos, record, valueFormat1);
            return true;
        }

        return false;
    }

    private static int ValueRecordSize(int valueFormat) => System.Numerics.BitOperations.PopCount((uint)(valueFormat & 0xFF)) * 2;

    /// <summary>The XAdvance field of a value record, which follows XPlacement and YPlacement when they are present.</summary>
    private static int XAdvance(ReadOnlySpan<byte> gpos, int record, int valueFormat)
    {
        if ((valueFormat & 0x4) == 0)
            return 0;
        var offset = 0;
        if ((valueFormat & 0x1) != 0)
            offset += 2;
        if ((valueFormat & 0x2) != 0)
            offset += 2;
        return I16(gpos, record + offset);
    }

    private static int CoverageIndex(ReadOnlySpan<byte> gpos, int coverage, ushort glyph)
    {
        var format = U16(gpos, coverage);
        var count = U16(gpos, coverage + 2);
        if (format == 1)
        {
            var lo = 0;
            var hi = count - 1;
            while (lo <= hi)
            {
                var mid = (lo + hi) >> 1;
                var g = U16(gpos, coverage + 4 + mid * 2);
                if (g == glyph)
                    return mid;
                if (g < glyph)
                    lo = mid + 1;
                else
                    hi = mid - 1;
            }

            return -1;
        }

        if (format == 2)
        {
            var lo = 0;
            var hi = count - 1;
            while (lo <= hi)
            {
                var mid = (lo + hi) >> 1;
                var record = coverage + 4 + mid * 6;
                var start = U16(gpos, record);
                var end = U16(gpos, record + 2);
                if (glyph < start)
                    hi = mid - 1;
                else if (glyph > end)
                    lo = mid + 1;
                else
                    return U16(gpos, record + 4) + (glyph - start);
            }

            return -1;
        }

        return -1;
    }

    private static int ClassOf(ReadOnlySpan<byte> gpos, int classDef, ushort glyph)
    {
        var format = U16(gpos, classDef);
        if (format == 1)
        {
            var start = U16(gpos, classDef + 2);
            var count = U16(gpos, classDef + 4);
            var index = glyph - start;
            return index >= 0 && index < count ? U16(gpos, classDef + 6 + index * 2) : 0;
        }

        if (format == 2)
        {
            var count = U16(gpos, classDef + 2);
            var lo = 0;
            var hi = count - 1;
            while (lo <= hi)
            {
                var mid = (lo + hi) >> 1;
                var record = classDef + 4 + mid * 6;
                var start = U16(gpos, record);
                var end = U16(gpos, record + 2);
                if (glyph < start)
                    hi = mid - 1;
                else if (glyph > end)
                    lo = mid + 1;
                else
                    return U16(gpos, record + 4);
            }
        }

        return 0;
    }

    /// <summary>The legacy <c>kern</c> table, format 0 (sorted pairs), horizontal subtables only.</summary>
    private sealed class KernTable
    {
        private readonly ReadOnlyMemory<byte> _table;
        private readonly List<(int Pairs, int Count)> _subtables;

        private KernTable(ReadOnlyMemory<byte> table, List<(int Pairs, int Count)> subtables)
        {
            _table = table;
            _subtables = subtables;
        }

        public static KernTable? TryParse(ReadOnlyMemory<byte> table)
        {
            var span = table.Span;
            if (span.Length < 4 || U16(span, 0) != 0)
                return null; // only the Windows form (version 0); Apple's 32-bit version is not read
            var count = U16(span, 2);
            var offset = 4;
            var subtables = new List<(int, int)>();
            for (var i = 0; i < count && offset + 6 <= span.Length; i++)
            {
                var length = U16(span, offset + 2);
                var coverage = U16(span, offset + 4);
                var format = coverage >> 8;
                var horizontal = (coverage & 1) != 0;
                if (format == 0 && horizontal && offset + 14 <= span.Length)
                {
                    var pairs = U16(span, offset + 6);
                    subtables.Add((offset + 14, pairs));
                }

                if (length == 0)
                    break;
                offset += length;
            }

            return subtables.Count > 0 ? new KernTable(table, subtables) : null;
        }

        public int Lookup(ushort left, ushort right)
        {
            var span = _table.Span;
            var key = (left << 16) | right;
            var total = 0;
            foreach (var (pairs, count) in _subtables)
            {
                var lo = 0;
                var hi = count - 1;
                while (lo <= hi)
                {
                    var mid = (lo + hi) >> 1;
                    var record = pairs + mid * 6;
                    if (record + 6 > span.Length)
                        break;
                    var candidate = (int)U32(span, record);
                    if (candidate == key)
                    {
                        total += I16(span, record + 4);
                        break;
                    }

                    if (candidate < key)
                        lo = mid + 1;
                    else
                        hi = mid - 1;
                }
            }

            return total;
        }
    }
}
