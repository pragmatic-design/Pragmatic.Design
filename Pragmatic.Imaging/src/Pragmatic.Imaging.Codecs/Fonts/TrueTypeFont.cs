using System.Text;
using static Pragmatic.Imaging.Codecs.Fonts.BigEndian;

namespace Pragmatic.Imaging.Codecs.Fonts;

/// <summary>
///     A TrueType or OpenType font file, parsed for what a PDF producer needs: the metrics of
///     <c>head</c>, <c>hhea</c> and <c>OS/2</c>, the names, the character map, the advance widths, the
///     glyph outlines by id (for subsetting) and the kerning. The file's bytes are kept as given; the
///     tables are read in place.
/// </summary>
/// <remarks>
///     Fonts with CFF outlines (<c>OTTO</c>) keep their glyphs in the <c>CFF </c> table, parsed and
///     subset by <see cref="CffFont" />; <see cref="GlyphData" /> is for TrueType outlines only.
/// </remarks>
internal sealed partial class TrueTypeFont
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly Dictionary<string, (int Offset, int Length)> _tables = new(StringComparer.Ordinal);
    private readonly ushort[] _advances;
    private readonly short[] _leftSideBearings;
    private readonly int[] _loca;
    private readonly Dictionary<int, ushort> _cmap;
    private GposKerning? _kerning;
    private bool _kerningLoaded;

    private TrueTypeFont(ReadOnlyMemory<byte> data)
    {
        _data = data;
        var span = data.Span;
        if (span.Length < 12)
            throw new FontFormatException("The file is too short to be a font.");

        var tag = U32(span, 0);
        if (tag is not (0x00010000 or 0x74727565 /* true */ or 0x4F54544F /* OTTO */))
            throw new FontFormatException("The file is not a TrueType or OpenType font (a collection must be opened by face).");
        IsCff = tag == 0x4F54544F;

        ReadTableDirectory(span, 0);
        var head = Table("head");
        UnitsPerEm = U16(head, 18);
        if (UnitsPerEm == 0)
            throw new FontFormatException("The font has zero units per em.");
        XMin = I16(head, 36);
        YMin = I16(head, 38);
        XMax = I16(head, 40);
        YMax = I16(head, 42);
        var macStyle = U16(head, 44);
        IndexToLocFormat = I16(head, 50);

        var maxp = Table("maxp");
        GlyphCount = U16(maxp, 4);

        var hhea = Table("hhea");
        Ascender = I16(hhea, 4);
        Descender = I16(hhea, 6);
        LineGap = I16(hhea, 8);
        var metricCount = U16(hhea, 34);

        var hmtx = Table("hmtx");
        (_advances, _leftSideBearings) = ReadHorizontalMetrics(hmtx, metricCount, GlyphCount);

        if (TryGetTable("OS/2", out var os2))
        {
            WeightClass = U16(os2, 4);
            var selection = U16(os2, 62);
            IsItalic = (selection & 1) != 0 || (macStyle & 2) != 0;
            TypoAscender = I16(os2, 68);
            TypoDescender = I16(os2, 70);
            TypoLineGap = I16(os2, 72);
            if (os2.Length >= 90)
                CapHeight = I16(os2, 88);
        }
        else
        {
            WeightClass = (macStyle & 1) != 0 ? (ushort)700 : (ushort)400;
            IsItalic = (macStyle & 2) != 0;
            TypoAscender = Ascender;
            TypoDescender = Descender;
            TypoLineGap = LineGap;
        }

        if (CapHeight == 0)
            CapHeight = (short)(Ascender * 0.7);

        if (TryGetTable("post", out var post))
            ItalicAngle = I32(post, 4) / 65536.0;

        (FamilyName, SubfamilyName, FullName, PostScriptName) = ReadNames();

        HasGlyphOutlines = IsCff ? _tables.ContainsKey("CFF ") : _tables.ContainsKey("glyf") && _tables.ContainsKey("loca");
        _loca = HasGlyphOutlines && !IsCff ? ReadLoca() : [];
        _cmap = ReadCmap();
    }

    public static TrueTypeFont Parse(ReadOnlyMemory<byte> data) => new(data);

    /// <summary>The file as given, for embedding whole or for subsetting.</summary>
    public ReadOnlyMemory<byte> Data => _data;

    public bool IsCff { get; }

    public bool HasGlyphOutlines { get; }

    public ushort UnitsPerEm { get; }

    public ushort GlyphCount { get; }

    public short Ascender { get; }

    public short Descender { get; }

    public short LineGap { get; }

    public short TypoAscender { get; }

    public short TypoDescender { get; }

    public short TypoLineGap { get; }

    public short CapHeight { get; }

    public double ItalicAngle { get; }

    public short XMin { get; }

    public short YMin { get; }

    public short XMax { get; }

    public short YMax { get; }

    public short IndexToLocFormat { get; }

    public ushort WeightClass { get; }

    public bool IsItalic { get; }

    public string FamilyName { get; }

    public string SubfamilyName { get; }

    public string FullName { get; }

    public string PostScriptName { get; }

    /// <summary>The glyph for a code point, or 0 (the missing glyph) when the font has none.</summary>
    public ushort GlyphId(int codepoint) => _cmap.TryGetValue(codepoint, out var glyph) ? glyph : (ushort)0;

    public bool HasGlyph(int codepoint) => _cmap.ContainsKey(codepoint);

    private Dictionary<ushort, int>? _reverseCmap;

    /// <summary>The code point a glyph stands for, the Unicode cmap read backwards (the lowest when several map to it); -1 when none does.</summary>
    public int CodepointOf(ushort glyph)
    {
        if (_reverseCmap is null)
        {
            var reverse = new Dictionary<ushort, int>(_cmap.Count);
            foreach (var (codepoint, id) in _cmap)
            {
                if (!reverse.TryGetValue(id, out var existing) || codepoint < existing)
                    reverse[id] = codepoint;
            }

            _reverseCmap = reverse;
        }

        return _reverseCmap.TryGetValue(glyph, out var result) ? result : -1;
    }

    /// <summary>The advance width of a glyph, in font units.</summary>
    public ushort AdvanceWidth(ushort glyph) => _advances[Math.Min(glyph, _advances.Length - 1)];

    public short LeftSideBearing(ushort glyph) => glyph < _leftSideBearings.Length ? _leftSideBearings[glyph] : (short)0;

    /// <summary>The kerning in font units to add between two glyphs: negative pulls them together. Zero without a kerning table.</summary>
    public int Kerning(ushort left, ushort right)
    {
        if (!_kerningLoaded)
        {
            _kerning = GposKerning.TryLoad(this);
            _kerningLoaded = true;
        }

        return _kerning?.Lookup(left, right) ?? 0;
    }

    /// <summary>The CFF program of an OpenType CFF font, parsed once.</summary>
    public CffFont Cff => _cff ??= IsCff && TryGetTableRange("CFF ", out var offset, out var length)
        ? CffFont.Parse(_data.Slice(offset, length))
        : throw new FontFormatException("The font has no CFF program.");

    private CffFont? _cff;

    /// <summary>The raw outline record of a TrueType glyph: empty for a glyph without contours, or for a CFF font.</summary>
    public ReadOnlySpan<byte> GlyphData(ushort glyph)
    {
        if (!HasGlyphOutlines || IsCff || glyph >= GlyphCount)
            return default;
        var glyf = Table("glyf");
        var start = _loca[glyph];
        var end = _loca[glyph + 1];
        if (end <= start || end > glyf.Length)
            return default;
        return glyf.Slice(start, end - start);
    }

    public bool TryGetTable(string tag, out ReadOnlySpan<byte> table)
    {
        if (_tables.TryGetValue(tag, out var entry))
        {
            table = _data.Span.Slice(entry.Offset, entry.Length);
            return true;
        }

        table = default;
        return false;
    }

    public ReadOnlySpan<byte> Table(string tag)
        => TryGetTable(tag, out var table) ? table : throw new FontFormatException($"The font has no '{tag}' table.");

    /// <summary>Where a table lies in <see cref="Data" />, for a reader that keeps the memory rather than a span.</summary>
    public bool TryGetTableRange(string tag, out int offset, out int length)
    {
        if (_tables.TryGetValue(tag, out var entry))
        {
            (offset, length) = entry;
            return true;
        }

        offset = length = 0;
        return false;
    }

    /// <summary>The tags of the tables the file holds.</summary>
    public IEnumerable<string> TableTags => _tables.Keys;

    private void ReadTableDirectory(ReadOnlySpan<byte> span, int offset)
    {
        var count = U16(span, offset + 4);
        var record = offset + 12;
        for (var i = 0; i < count; i++, record += 16)
        {
            if (record + 16 > span.Length)
                throw new FontFormatException("The table directory runs past the end of the file.");
            var tag = Tag(span, record);
            var tableOffset = U32(span, record + 8);
            var length = U32(span, record + 12);
            if (tableOffset > (uint)span.Length || length > (uint)span.Length - tableOffset)
                throw new FontFormatException($"Table '{tag}' lies outside the file.");
            _tables[tag] = ((int)tableOffset, (int)length);
        }
    }

    private static (ushort[] Advances, short[] Bearings) ReadHorizontalMetrics(ReadOnlySpan<byte> hmtx, int metricCount, int glyphCount)
    {
        if (metricCount == 0 || hmtx.Length < metricCount * 4)
            throw new FontFormatException("The horizontal metrics are shorter than the font declares.");
        var advances = new ushort[metricCount];
        var bearings = new short[glyphCount];
        for (var i = 0; i < metricCount; i++)
        {
            advances[i] = U16(hmtx, i * 4);
            if (i < glyphCount)
                bearings[i] = I16(hmtx, i * 4 + 2);
        }

        // Glyphs past the last metric share its advance and have their own bearings after the array.
        var tail = metricCount * 4;
        for (var g = metricCount; g < glyphCount && tail + 2 <= hmtx.Length; g++, tail += 2)
            bearings[g] = I16(hmtx, tail);
        return (advances, bearings);
    }

    private int[] ReadLoca()
    {
        var loca = Table("loca");
        var entries = GlyphCount + 1;
        var offsets = new int[entries];
        if (IndexToLocFormat == 0)
        {
            if (loca.Length < entries * 2)
                throw new FontFormatException("The glyph location table is shorter than the glyph count needs.");
            for (var i = 0; i < entries; i++)
                offsets[i] = U16(loca, i * 2) * 2;
        }
        else
        {
            if (loca.Length < entries * 4)
                throw new FontFormatException("The glyph location table is shorter than the glyph count needs.");
            for (var i = 0; i < entries; i++)
                offsets[i] = (int)U32(loca, i * 4);
        }

        return offsets;
    }
}
