using System.Globalization;
using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Graphics;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Editing;

/// <summary>
///     The text of the stamps of one edit, set in embedded subset fonts: the family a stamp names, when the machine has it,
///     else the packaged Noto Sans, with each character the font lacks drawn from Noto Sans, and the pair kerning the font
///     gives. A line is never wrapped: a stamp breaks lines where its text does. The fonts are written once, at the end, when
///     every glyph is known. Form fields' appearances set their text the same way, under fonts named with their own prefix.
/// </summary>
internal sealed class StampText(IPdfObjectWriter file, string resourcePrefix = "PragmaticStampFont")
{
    private readonly Dictionary<TrueTypeFont, EmbeddedFont> _embedded = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, TrueTypeFont> _families = new(StringComparer.OrdinalIgnoreCase);
    private TrueTypeFont? _fallback;

    /// <summary>The packaged regular face: the default, and where a character the chosen face lacks comes from.</summary>
    private TrueTypeFont Fallback => _fallback ??= PackagedFonts.Faces.First(static f => f is { Weight: 400, Italic: false }).Load();

    /// <summary>The lines of <paramref name="text" /> in the stamp's font, each as runs of glyphs of one font.</summary>
    public List<StampLine> Shape(string text, string? family, double size)
    {
        var primary = Face(family);
        var lines = new List<StampLine>();
        foreach (var line in text.Split('\n'))
            lines.Add(ShapeLine(line.TrimEnd('\r'), primary, size));
        return lines;
    }

    /// <summary>The font resources for the fonts the shaped text used, under the names its runs show them by.</summary>
    public static PdfDictionary Resources(IEnumerable<StampLine> lines)
    {
        var fonts = new PdfDictionary();
        foreach (var line in lines)
        {
            foreach (var run in line.Runs)
                fonts.Set(run.Font.ResourceName, run.Font.Reference);
        }

        return fonts;
    }

    /// <summary>Writes every font used, subset to the glyphs the stamps drew.</summary>
    public void Finish()
    {
        foreach (var font in _embedded.Values)
            font.Write(file);
    }

    private TrueTypeFont Face(string? family)
    {
        if (family is null)
            return Fallback;
        if (!_families.TryGetValue(family, out var font))
        {
            font = SystemFontCollection.Current.Find(family)?.Load() ?? Fallback;
            _families[family] = font;
        }

        return font;
    }

    private EmbeddedFont Embed(TrueTypeFont font)
    {
        if (!_embedded.TryGetValue(font, out var embedded))
        {
            var name = resourcePrefix + _embedded.Count.ToString(CultureInfo.InvariantCulture);
            embedded = new EmbeddedFont(font, name, file.Allocate());
            _embedded[font] = embedded;
        }

        return embedded;
    }

    private StampLine ShapeLine(string line, TrueTypeFont primary, double size)
    {
        var runs = new List<StampRun>(1);
        var glyphs = new List<ushort>(line.Length);
        var adjustments = new List<int>(line.Length);
        EmbeddedFont? current = null;
        ushort previous = 0; // the original id, for kerning
        var width = 0.0;
        foreach (var rune in line.EnumerateRunes())
        {
            var font = primary.HasGlyph(rune.Value) || !Fallback.HasGlyph(rune.Value) ? primary : Fallback;
            var embedded = Embed(font);
            if (!ReferenceEquals(embedded, current))
            {
                Flush();
                current = embedded;
            }

            var glyph = font.GlyphId(rune.Value);
            if (glyphs.Count > 0)
            {
                // Kerning between the previous glyph and this one, shown after the previous glyph in thousandths of the size.
                var adjust = -(int)Math.Round(font.Kerning(previous, glyph) * 1000.0 / font.UnitsPerEm);
                adjustments[^1] = adjust;
                width -= adjust * size / 1000.0;
            }

            glyphs.Add(embedded.Use(glyph, rune.Value));
            adjustments.Add(0);
            width += font.AdvanceWidth(glyph) * size / font.UnitsPerEm;
            previous = glyph;
        }

        Flush();
        return new StampLine(runs, width);

        void Flush()
        {
            if (current is null || glyphs.Count == 0)
                return;
            runs.Add(new StampRun(current, [.. glyphs], [.. adjustments]));
            glyphs.Clear();
            adjustments.Clear();
        }
    }
}
