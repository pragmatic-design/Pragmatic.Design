using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Graphics;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     Turns text in a style into inline items, shaping each word with the style's font and, glyph by
///     glyph, its fallbacks. Shaping here is glyph lookup plus pair kerning: no ligatures, no complex
///     scripts yet.
/// </summary>
internal sealed class TextShaper
{
    /// <summary>Entries kept before the cache is emptied: enough for a document's vocabulary, bounded whatever the document's length.</summary>
    private const int CacheLimit = 8192;

    private readonly DocumentFonts _fonts;
    private readonly Dictionary<TextStyle, StyleCache> _caches = [];
    private readonly List<ushort> _glyphs = new(32); // scratch for ShapeWord
    private readonly List<int> _adjustments = new(32);
    private int _cached;

    public TextShaper(DocumentFonts fonts) => _fonts = fonts;

    /// <summary>The words and the space of one style: looked up by span, so a word already shaped allocates nothing.</summary>
    private sealed class StyleCache
    {
        public readonly Dictionary<string, InlineItem> Words = new(StringComparer.Ordinal);
        public readonly Dictionary<string, InlineItem>.AlternateLookup<ReadOnlySpan<char>> BySpan;
        public InlineItem? Space;

        public StyleCache() => BySpan = Words.GetAlternateLookup<ReadOnlySpan<char>>();
    }

    /// <summary>Splits text at spaces into words and single spaces, each shaped as an item.</summary>
    public void Shape(string text, TextStyle style, List<InlineItem> items)
    {
        // One hash of the style per call, not per word: the words then go by span.
        if (!_caches.TryGetValue(style, out var cache))
        {
            cache = new StyleCache();
            _caches[style] = cache;
        }

        var start = 0;
        for (var i = 0; i <= text.Length; i++)
        {
            var atSpace = i < text.Length && text[i] == ' ';
            var atEnd = i == text.Length;
            if (!atSpace && !atEnd)
                continue;
            if (i > start)
                items.Add(Word(cache, text.AsSpan(start, i - start), style));
            if (atSpace)
                items.Add(cache.Space ??= ShapeWord(" ", style, true));
            start = i + 1;
        }
    }

    /// <summary>A word through the cache: the same word in the same style is one item, shaped once, shared by every line that shows it.</summary>
    private InlineItem Word(StyleCache cache, ReadOnlySpan<char> word, TextStyle style)
    {
        if (cache.BySpan.TryGetValue(word, out var item))
            return item;

        item = ShapeWord(word, style, false);
        if (_cached >= CacheLimit)
        {
            foreach (var other in _caches.Values)
                other.Words.Clear();
            _cached = 0;
        }

        cache.Words[item.Text] = item;
        _cached++;
        return item;
    }

    /// <summary>An item that reserves the room of <paramref name="widest" /> and is painted at the end with the field's value.</summary>
    public InlineItem ShapeLate(LateField field, string widest, TextStyle style)
    {
        var placeholder = ShapeWord(widest, style, false);
        return new InlineItem(placeholder.Runs, style, placeholder.Width, false, widest) { Late = field };
    }

    /// <summary>A word through the cache, for pieces of a broken word: "SKU-00" repeats on every row of a report.</summary>
    public InlineItem CachedWord(ReadOnlySpan<char> word, TextStyle style)
    {
        if (!_caches.TryGetValue(style, out var cache))
        {
            cache = new StyleCache();
            _caches[style] = cache;
        }

        return Word(cache, word, style);
    }

    /// <summary>The width a word would take, with nothing allocated and no glyph recorded as used: for finding where a wide word breaks.</summary>
    public double Measure(ReadOnlySpan<char> word, TextStyle style)
    {
        var cascade = _fonts.Cascade(style);
        var size = style.DrawnSize;
        var width = 0.0;
        TrueTypeFont? current = null;
        ushort previous = 0;
        var inRun = 0; // glyphs in the current font's run: kerning and spacing apply from the second on, as ShapeWord does
        foreach (var rune in word.EnumerateRunes())
        {
            var face = cascade[0];
            foreach (var candidate in cascade)
            {
                if (candidate.Load().HasGlyph(rune.Value))
                {
                    face = candidate;
                    break;
                }
            }

            var font = face.Load();
            if (!ReferenceEquals(font, current))
            {
                current = font;
                previous = 0;
                inRun = 0;
            }

            var glyph = font.GlyphId(rune.Value);
            if (inRun > 0)
                width += font.Kerning(previous, glyph) * size / font.UnitsPerEm + style.LetterSpacing;
            width += font.AdvanceWidth(glyph) * size / font.UnitsPerEm;
            previous = glyph;
            inRun++;
        }

        return width;
    }

    public InlineItem ShapeWord(ReadOnlySpan<char> word, TextStyle style, bool isSpace)
    {
        var cascade = _fonts.Cascade(style);
        var size = style.DrawnSize;
        var runs = new List<GlyphRun>(1);
        var glyphs = _glyphs; // subset ids, as the content stream shows them
        var adjustments = _adjustments;
        glyphs.Clear();
        adjustments.Clear();
        EmbeddedFont? current = null;
        var width = 0.0;
        var runWidth = 0.0;
        ushort previous = 0; // original id, for kerning

        foreach (var rune in word.EnumerateRunes())
        {
            var face = cascade[0];
            foreach (var candidate in cascade)
            {
                if (candidate.Load().HasGlyph(rune.Value))
                {
                    face = candidate;
                    break;
                }
            }

            var font = _fonts.Embed(face);
            if (!ReferenceEquals(font, current))
            {
                Flush();
                current = font;
                previous = 0;
            }

            var glyph = font.Font.GlyphId(rune.Value);
            var units = font.Font.UnitsPerEm;
            if (glyphs.Count > 0)
            {
                // Kerning between the previous glyph and this one, applied after the previous glyph.
                var kern = font.Font.Kerning(previous, glyph);
                var adjust = -(int)Math.Round(kern * 1000.0 / units) - (int)Math.Round(style.LetterSpacing * 1000.0 / size);
                adjustments[^1] = adjust;
                var gap = -adjust * size / 1000.0;
                width += gap;
                runWidth += gap;
            }

            glyphs.Add(font.Use(glyph, rune.Value));
            adjustments.Add(0);
            var advance = font.Font.AdvanceWidth(glyph) * size / units;
            width += advance;
            runWidth += advance;
            previous = glyph;
        }

        Flush();
        return new InlineItem(runs, style, width, isSpace, word.ToString());

        void Flush()
        {
            if (current is null || glyphs.Count == 0)
                return;
            runs.Add(new GlyphRun(current, style, [.. glyphs], [.. adjustments], runWidth));
            glyphs.Clear();
            adjustments.Clear();
            runWidth = 0;
        }
    }
}
