using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Rendering;

namespace Pragmatic.Pdf.Extraction;

// The text-showing operators: each shown code becomes a positioned piece, horizontally or down a column.
internal sealed partial class ContentTextCollector
{
    private void Show(TextState text, in PdfMatrix ctm, List<PdfObject> operands)
    {
        if (operands.Count > 0 && operands[^1] is PdfString s)
            ShowString(text, ctm, s.Bytes.Span);
    }

    private void ShowArray(TextState text, in PdfMatrix ctm, PdfArray array)
    {
        for (var i = 0; i < array.Count; i++)
        {
            switch (array[i])
            {
                case PdfString s:
                    ShowString(text, ctm, s.Bytes.Span);
                    break;
                case PdfNumber adjustment when text.Font is { Vertical: true }:
                    // In vertical writing the adjustment moves along the column: positive moves down (§9.4.3).
                    text.Tm = PdfMatrix.Translation(0, -adjustment.Value / 1000 * text.Size).Multiply(text.Tm);
                    break;
                case PdfNumber adjustment:
                    // A positional adjustment, in thousandths of text space: negative moves right.
                    var tx = -adjustment.Value / 1000 * text.Size * text.HorizontalScale;
                    text.Tm = PdfMatrix.Translation(tx, 0).Multiply(text.Tm);
                    break;
            }
        }
    }

    private void ShowString(TextState text, in PdfMatrix ctm, ReadOnlySpan<byte> bytes)
    {
        if (text.Font is null)
        {
            // No font set, or one the resources lack: the bytes still take room, read as Latin-1 at half an em each.
            foreach (var b in bytes)
                Emit(text, ctm, ((char)b).ToString(), 0.5, b == 32);
            return;
        }

        _codes.Clear();
        text.Font.Decode(bytes, _codes);
        foreach (var code in _codes)
        {
            if (code.Vertical)
                EmitVertical(text, ctm, code);
            else
                Emit(text, ctm, code.Text, code.Width, code.IsWordSpace);
        }
    }

    /// <summary>
    ///     A glyph in vertical writing (§9.7.4.3): the current point is its vertical origin, the advance runs down the column
    ///     by w1 without horizontal scaling, and its box is the horizontal width across, centred on that origin, by the advance.
    /// </summary>
    private void EmitVertical(TextState text, in PdfMatrix ctm, in DecodedCode code)
    {
        var placed = text.Tm.Multiply(ctm);
        var trm = new PdfMatrix(text.Size * text.HorizontalScale, 0, 0, text.Size, 0, text.Rise).Multiply(placed);
        var (x0, y0) = trm.Apply(0, 0);
        var advance = code.VerticalAdvance * text.Size + text.CharSpacing + (code.IsWordSpace ? text.WordSpacing : 0);
        var (x1, y1) = placed.Apply(0, advance);
        var (ox, oy) = placed.Apply(0, 0);
        var size = text.Size * Math.Sqrt(Math.Abs(placed.Determinant));
        var (lx, ly) = trm.Apply(-code.Width / 2, 0);
        var (rx, ry) = trm.Apply(code.Width / 2, 0);
        Add(new PositionedText(code.Text, x0, y0, x0 + (x1 - ox), y0 + (y1 - oy), size, code.IsWordSpace || code.Text == " ")
        {
            AscentX = lx - x0, AscentY = ly - y0, DescentX = rx - x0, DescentY = ry - y0,
            FontName = text.Font?.Name ?? "",
            Color = text.RenderingMode is PdfTextRenderingMode.Stroke or PdfTextRenderingMode.StrokeClip ? _paint.Stroke : _paint.Fill,
            Mode = text.RenderingMode,
            Vertical = true,
        });
        text.Tm = PdfMatrix.Translation(0, advance).Multiply(text.Tm);
    }

    private void Emit(TextState text, in PdfMatrix ctm, string glyphText, double width, bool isWordSpace)
    {
        var placed = text.Tm.Multiply(ctm);
        var trm = new PdfMatrix(text.Size * text.HorizontalScale, 0, 0, text.Size, 0, text.Rise).Multiply(placed);
        var (x0, y0) = trm.Apply(0, 0);
        var advance = (width * text.Size + text.CharSpacing + (isWordSpace ? text.WordSpacing : 0)) * text.HorizontalScale;
        var (x1, y1) = placed.Apply(advance, 0);
        var (ox, oy) = placed.Apply(0, 0);
        var size = text.Size * Math.Sqrt(Math.Abs(placed.Determinant));
        var (ascent, descent) = text.Font is { } font ? (font.Ascent, font.Descent) : (FontDecoder.AssumedAscent, FontDecoder.AssumedDescent);
        var (ax, ay) = trm.Apply(0, ascent);
        var (dx, dy) = trm.Apply(0, descent);
        var piece = new PositionedText(glyphText, x0, y0, x0 + (x1 - ox), y0 + (y1 - oy), size, isWordSpace || glyphText == " ")
        {
            AscentX = ax - x0, AscentY = ay - y0, DescentX = dx - x0, DescentY = dy - y0,
            FontName = text.Font?.Name ?? "",
            Color = text.RenderingMode is PdfTextRenderingMode.Stroke or PdfTextRenderingMode.StrokeClip ? _paint.Stroke : _paint.Fill,
            Mode = text.RenderingMode,
        };
        Add(piece);
        text.Tm = PdfMatrix.Translation(advance, 0).Multiply(text.Tm);
    }

    private void Add(in PositionedText piece)
    {
        if (Marked is null)
            output.Add(piece);
        else if (CurrentMcid >= 0)
            Marked.Add(CurrentMcid, piece);
    }
}
