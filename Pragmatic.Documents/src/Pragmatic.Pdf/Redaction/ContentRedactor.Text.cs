using System.Globalization;
using Pragmatic.Pdf.Extraction;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Redaction;

// The text-showing operators: each code is placed as extraction places it, and one an area takes is removed. A show that
// loses a code is written again as a TJ whose strings hold the codes kept and whose numbers move the text matrix by what
// each code removed would have, so every glyph after it lands where it did; ' and " keep their line move and spacing.
internal sealed partial class ContentRedactor
{
    private void Show(ReadOnlySpan<byte> op, int ordinal, ReadOnlySpan<byte> data)
    {
        using var show = new PooledByteWriter(64);
        var removed = 0;
        switch (op)
        {
            case [(byte)'T', (byte)'j']:
                if (_operands.Count > 0 && _operands[1].IsString)
                    removed += ShowString(_operands.Bytes(_operands[1], data), show);
                break;
            case [(byte)'T', (byte)'J']:
                if (_operands.Count > 0 && _operands[1].Kind == PdfTokenKind.ArrayOpen)
                    removed += ShowArray(_operands[1], data, show);
                break;
            case [(byte)'\'']:
                _text.NextLine(0, -_text.Leading);
                if (_operands.Count > 0 && _operands[1].IsString)
                    removed += ShowString(_operands.Bytes(_operands[1], data), show);
                break;
            default: // "
                if (_operands.TryNumber(3, out var aw) && _operands.TryNumber(2, out var ac))
                {
                    _text.WordSpacing = aw;
                    _text.CharSpacing = ac;
                }

                _text.NextLine(0, -_text.Leading);
                if (_operands.Count > 0 && _operands[1].IsString)
                    removed += ShowString(_operands.Bytes(_operands[1], data), show);
                break;
        }

        if (removed == 0 || _context.Checking)
            return;
        _context.Glyphs += removed;
        using var replacement = new PooledByteWriter(show.WrittenCount + 48);
        if (op is [(byte)'"'])
        {
            ContentBytes.Number(replacement, _text.WordSpacing);
            ContentBytes.Raw(replacement, "Tw "u8);
            ContentBytes.Number(replacement, _text.CharSpacing);
            ContentBytes.Raw(replacement, "Tc "u8);
        }

        if (op is [(byte)'\''] or [(byte)'"'])
            ContentBytes.Raw(replacement, "T*\n"u8);
        ContentBytes.Raw(replacement, "["u8);
        ContentBytes.Raw(replacement, show.WrittenSpan);
        ContentBytes.Raw(replacement, "] TJ"u8);
        _replacements[ordinal] = replacement.WrittenSpan.ToArray();
    }

    private int ShowArray(in ContentOperand array, ReadOnlySpan<byte> data, PooledByteWriter show)
    {
        var removed = 0;
        foreach (ref readonly var item in _operands.Items(array))
        {
            if (item.IsString)
            {
                removed += ShowString(_operands.Bytes(item, data), show);
                continue;
            }

            if (_text.Font is { Vertical: true })
                _text.Tm = PdfMatrix.Translation(0, -item.Number / 1000 * _text.Size).Multiply(_text.Tm);
            else
                _text.Tm = PdfMatrix.Translation(-item.Number / 1000 * _text.Size * _text.HorizontalScale, 0).Multiply(_text.Tm);
            ContentBytes.Number(show, item.Number);
        }

        return removed;
    }

    /// <summary>
    ///     Places each code of <paramref name="bytes" />, moving the text matrix past it, and writes into <paramref name="show" />
    ///     the string of the codes kept and, for each removed, the number that moves as far. Returns how many were removed.
    /// </summary>
    private int ShowString(ReadOnlySpan<byte> bytes, PooledByteWriter show)
    {
        _codes.Clear();
        if (_text.Font is null)
        {
            // No font, or one the resources lack: each byte a code, half an em wide, as extraction reads it.
            foreach (var b in bytes)
                _codes.Add(new DecodedCode(((char)b).ToString(), 0.5, b == 32));
        }
        else
        {
            _text.Font.Decode(bytes, _codes);
        }

        var removed = 0;
        var offset = 0;
        var kept = -1; // where the run of kept codes not yet written starts
        foreach (var code in _codes)
        {
            var glyph = code.Vertical
                ? GlyphPlacement.Vertical(_text, _ctm, code)
                : GlyphPlacement.Horizontal(_text, _ctm, code.Width, code.IsWordSpace);
            if (Takes(glyph.Bounds, code.Text))
            {
                if (kept >= 0)
                {
                    ContentBytes.Hex(show, bytes[kept..offset]);
                    kept = -1;
                }

                // A TJ number n moves the text matrix by -n/1000 of the font size, horizontally scaled in horizontal writing
                // as the glyph's advance is; a font size of 0 has no number to match, and the text after moves by the spacing.
                if (_text.Size != 0)
                    ContentBytes.Number(show, -glyph.TextAdvance * 1000 / _text.Size);
                removed++;
            }
            else if (kept < 0)
            {
                kept = offset;
            }

            _text.Tm = code.Vertical
                ? PdfMatrix.Translation(0, glyph.TextAdvance).Multiply(_text.Tm)
                : PdfMatrix.Translation(glyph.TextAdvance * _text.HorizontalScale, 0).Multiply(_text.Tm);
            offset += code.Length;
        }

        if (kept >= 0)
            ContentBytes.Hex(show, bytes[kept..Math.Min(offset, bytes.Length)]);
        return removed;
    }

    /// <summary>Whether the glyph goes: under an area, or in a hidden layer; a check reports it instead.</summary>
    private bool Takes(in PdfRectangle box, string text)
    {
        if (InOverlay)
            return false;
        if (!Hidden && _context.TakingGlyph(box) is null)
            return false;
        if (_context.Checking)
        {
            if (!Hidden)
                _context.Leftover(string.Create(CultureInfo.InvariantCulture, $"the glyph '{text}' at ({box.Left:0.##}, {box.Bottom:0.##})"));
            return false;
        }

        ContentRemoved();
        return true;
    }
}
