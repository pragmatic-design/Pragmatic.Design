using System.Globalization;
using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

internal sealed partial class SvgRenderer
{
    /// <summary>
    ///     The characters of a text element, laid out: its white space handled as <c>xml:space</c> says, each character at
    ///     the position its <c>x</c>, <c>y</c>, <c>dx</c> and <c>dy</c> give (an element's lists, or its ancestors' within the
    ///     text, by the character's place among the element's own), turned by its <c>rotate</c>, advanced by its glyph's
    ///     width, the pair's kerning, <c>letter-spacing</c> and <c>word-spacing</c>; then each chunk, which an absolute
    ///     position starts, moved as its <c>text-anchor</c> says. No shaping, as for the core's text: no ligatures, no
    ///     reordering.
    /// </summary>
    private static List<SvgTextCharacter> TextCharacters(SvgFrame text, SvgState state)
    {
        var frames = new Dictionary<SvgElement, SvgFrame> { [text.Element] = text };
        var characters = new List<SvgTextCharacter>();
        var preserved = new List<bool>();
        foreach (var chunk in text.Element.Text)
        {
            if (Frame(chunk.Owner) is not { } owner)
                continue;
            var preserve = XmlSpace(chunk.Owner) == "preserve";
            var font = TextFont(owner);
            foreach (var rune in chunk.Characters.EnumerateRunes())
            {
                var c = rune.Value;
                if (preserve)
                {
                    if (c is '\n' or '\r' or '\t')
                        c = ' ';
                }
                else
                {
                    if (c is '\n' or '\r')
                        continue;
                    if (c == '\t')
                        c = ' ';
                    // Leading spaces go, and a space after a space, even a preserved one.
                    if (c == ' ' && (characters.Count == 0 || characters[^1].Codepoint == ' '))
                        continue;
                }

                characters.Add(new SvgTextCharacter(owner, c, font, owner.FontSize));
                preserved.Add(preserve);
            }
        }

        while (characters.Count > 0 && characters[^1].Codepoint == ' ' && !preserved[^1])
        {
            characters.RemoveAt(characters.Count - 1);
            preserved.RemoveAt(preserved.Count - 1);
        }

        Position(text, characters, state);
        return characters;

        // The frame of an element inside the text, or null when it, or an element between it and the text, is not displayed.
        SvgFrame? Frame(SvgElement element)
        {
            if (frames.TryGetValue(element, out var known))
                return known;
            if (element.Parent is not { } parent || Frame(parent) is not { } parentFrame)
                return null;
            var frame = new SvgFrame(element, parentFrame);
            if (!Displayed(frame) || !SvgConditions.Pass(element))
                return null;
            frames[element] = frame;
            return frame;
        }
    }

    private static void Position(SvgFrame text, List<SvgTextCharacter> characters, SvgState state)
    {
        // Each element's lists, read once, and how many of the text's characters it has had so far.
        var lists = new Dictionary<SvgElement, SvgTextPositions>();
        var pen = Vector2.Zero;
        var chunkStart = 0;
        for (var i = 0; i < characters.Count; i++)
        {
            var character = characters[i];
            float? x = null, y = null, dx = null, dy = null, rotate = null;
            for (var frame = character.Owner; frame is not null; frame = frame.Parent)
            {
                if (!lists.TryGetValue(frame.Element, out var positions))
                    lists[frame.Element] = positions = new SvgTextPositions(frame, state);
                var index = positions.Seen++;
                x ??= positions.X(index);
                y ??= positions.Y(index);
                dx ??= positions.Dx(index);
                dy ??= positions.Dy(index);
                rotate ??= positions.Rotate(index);
                if (ReferenceEquals(frame, text))
                    break;
            }

            var previous = i > 0 ? characters[i - 1] : null;
            if (i > 0 && (x is not null || y is not null))
            {
                Anchor(characters, chunkStart, i);
                chunkStart = i;
            }

            if (x is { } absoluteX)
                pen.X = absoluteX;
            else if (previous is not null && y is null && character.Owner.Value("font-kerning")?.Trim() != "none")
            {
                // The pair's kerning changes the first glyph's advance: it is the first one's font's, at its size, across
                // tspans as the text is set as one run.
                var font = previous.Font.Parsed;
                pen.X += font.Kerning(previous.Glyph, font.GlyphId(character.Codepoint)) * previous.Size / font.UnitsPerEm;
            }
            if (y is { } absoluteY)
                pen.Y = absoluteY;
            pen += new Vector2(dx ?? 0, dy ?? 0);
            character.Origin = pen;
            character.Rotate = rotate ?? 0;
            pen.X += character.Advance + Spacing(character.Owner, "letter-spacing", state);
            if (character.Codepoint == ' ')
                pen.X += Spacing(character.Owner, "word-spacing", state);
        }

        if (characters.Count > 0)
            Anchor(characters, chunkStart, characters.Count);
    }

    // Moves the characters of a chunk as the text-anchor of its first one says.
    private static void Anchor(List<SvgTextCharacter> characters, int start, int end)
    {
        var shift = characters[start].Owner.Value("text-anchor")?.Trim() switch
        {
            "middle" => 0.5f,
            "end" => 1f,
            _ => 0f,
        };
        if (shift == 0)
            return;
        var left = float.MaxValue;
        var right = float.MinValue;
        for (var i = start; i < end; i++)
        {
            left = MathF.Min(left, characters[i].Origin.X);
            right = MathF.Max(right, characters[i].Origin.X + characters[i].Advance);
        }

        var by = new Vector2((right - left) * shift, 0);
        for (var i = start; i < end; i++)
            characters[i].Origin -= by;
    }

    // letter-spacing or word-spacing: normal, or a length, an em the element's font size.
    private static float Spacing(SvgFrame frame, string property, SvgState state)
    {
        var text = frame.Value(property)?.Trim();
        if (text is null or "normal" || SvgLength.Parse(text) is not { } length)
            return 0;
        return length.Resolve(frame.FontSize, PercentBase(state, Axis.X), frame.RootFontSize);
    }

    // The font an element draws its characters in: the bold one for a computed weight above 500, the regular one below.
    private static Font TextFont(SvgFrame frame) => Weight(frame) > 500 ? Font.DefaultBold : Font.Default;

    // The computed font-weight: a number from 1 to 1000, normal or bold, or bolder or lighter than the parent's, as CSS
    // relates them; a value that is none of these is ignored and the parent's stands.
    private static int Weight(SvgFrame? frame)
    {
        if (frame is null)
            return 400;
        if (!frame.Element.Specified.TryGetValue("font-weight", out var text))
            return Weight(frame.Parent);
        var parent = Weight(frame.Parent);
        return text.Trim() switch
        {
            "normal" => 400,
            "bold" => 700,
            "bolder" => parent < 350 ? 400 : parent < 550 ? 700 : Math.Max(parent, 900),
            "lighter" => parent < 550 ? Math.Min(parent, 100) : parent < 750 ? 400 : 700,
            var number when int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out var weight) && weight is >= 1 and <= 1000 => weight,
            _ => parent,
        };
    }

    // xml:space from the element or the nearest ancestor that sets it.
    private static string? XmlSpace(SvgElement element)
    {
        for (var e = element; e is not null; e = e.Parent)
        {
            if (e.Attribute("xml:space") is { } value)
                return value.Trim();
        }

        return null;
    }
}
