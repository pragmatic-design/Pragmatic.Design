using System.Globalization;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     Walks an attribute's value the way SVG's micro-syntaxes read it: numbers as the grammar writes them (a sign, digits,
///     a fraction, an exponent; <c>1.5.5</c> is two numbers), separated by white space and at most one comma.
/// </summary>
internal ref struct SvgScanner(ReadOnlySpan<char> text)
{
    private readonly ReadOnlySpan<char> _text = text;

    public int Position { get; set; }

    public readonly bool AtEnd => Position >= _text.Length;

    public readonly char Current => _text[Position];

    public readonly ReadOnlySpan<char> Rest => _text[Position..];

    public void SkipSpaces()
    {
        while (Position < _text.Length && IsSpace(_text[Position]))
            Position++;
    }

    /// <summary>White space, then a comma if there is one, then white space.</summary>
    public void SkipSeparator()
    {
        SkipSpaces();
        if (Position < _text.Length && _text[Position] == ',')
        {
            Position++;
            SkipSpaces();
        }
    }

    public bool TrySkip(char c)
    {
        SkipSpaces();
        if (Position < _text.Length && _text[Position] == c)
        {
            Position++;
            return true;
        }

        return false;
    }

    /// <summary>A number at the current position, white space before it skipped; false, the position unchanged, when there is none.</summary>
    public bool TryNumber(out float value)
    {
        value = 0;
        var start = Position;
        SkipSpaces();
        var at = Position;
        var i = at;
        if (i < _text.Length && (_text[i] == '+' || _text[i] == '-'))
            i++;
        var digits = 0;
        while (i < _text.Length && char.IsAsciiDigit(_text[i]))
        {
            i++;
            digits++;
        }

        if (i < _text.Length && _text[i] == '.')
        {
            var fraction = i + 1;
            var after = fraction;
            while (after < _text.Length && char.IsAsciiDigit(_text[after]))
                after++;
            if (after > fraction || digits > 0)
            {
                digits += after - fraction;
                i = after;
            }
        }

        if (digits == 0)
        {
            Position = start;
            return false;
        }

        // An exponent only when digits follow it: "1em" is the number 1 and the unit em.
        if (i < _text.Length && (_text[i] == 'e' || _text[i] == 'E'))
        {
            var e = i + 1;
            if (e < _text.Length && (_text[e] == '+' || _text[e] == '-'))
                e++;
            var exponentStart = e;
            while (e < _text.Length && char.IsAsciiDigit(_text[e]))
                e++;
            if (e > exponentStart)
                i = e;
        }

        if (!double.TryParse(_text[at..i], NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            Position = start;
            return false;
        }

        value = (float)parsed;
        Position = i;
        return true;
    }

    /// <summary>An arc flag: a single 0 or 1, which needs no separator after it.</summary>
    public bool TryFlag(out bool flag)
    {
        flag = false;
        SkipSpaces();
        if (Position < _text.Length && (_text[Position] == '0' || _text[Position] == '1'))
        {
            flag = _text[Position] == '1';
            Position++;
            return true;
        }

        return false;
    }

    /// <summary>The letters at the current position: a unit, a keyword.</summary>
    public ReadOnlySpan<char> Word()
    {
        var start = Position;
        while (Position < _text.Length && (char.IsAsciiLetter(_text[Position]) || _text[Position] == '%'))
            Position++;
        return _text[start..Position];
    }

    public static bool IsSpace(char c) => c is ' ' or '\t' or '\n' or '\r' or '\f';
}
