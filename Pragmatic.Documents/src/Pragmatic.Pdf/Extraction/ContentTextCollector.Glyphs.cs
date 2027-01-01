using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Rendering;

namespace Pragmatic.Pdf.Extraction;

// The text-showing operators: each shown code becomes a positioned piece, horizontally or down a column.
internal sealed partial class ContentTextCollector
{
    private void Show(TextState text, in PdfMatrix ctm, ContentOperands operands, ReadOnlySpan<byte> content)
    {
        if (operands.Count > 0 && operands[1].IsString)
            ShowString(text, ctm, operands.Bytes(operands[1], content));
    }

    private void ShowArray(TextState text, in PdfMatrix ctm, ContentOperands operands, in ContentOperand array, ReadOnlySpan<byte> content)
    {
        foreach (ref readonly var item in operands.Items(array))
        {
            if (item.IsString)
            {
                ShowString(text, ctm, operands.Bytes(item, content));
            }
            else if (text.Font is { Vertical: true })
            {
                // In vertical writing the adjustment moves along the column: positive moves down (§9.4.3).
                text.Tm = PdfMatrix.Translation(0, -item.Number / 1000 * text.Size).Multiply(text.Tm);
            }
            else
            {
                // A positional adjustment, in thousandths of text space: negative moves right.
                var tx = -item.Number / 1000 * text.Size * text.HorizontalScale;
                text.Tm = PdfMatrix.Translation(tx, 0).Multiply(text.Tm);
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

    /// <summary>A glyph in vertical writing: placed as <see cref="GlyphPlacement.Vertical" /> says, its advance down the column.</summary>
    private void EmitVertical(TextState text, in PdfMatrix ctm, in DecodedCode code)
    {
        var g = GlyphPlacement.Vertical(text, ctm, code);
        Add(new PositionedText(code.Text, g.X, g.Y, g.X + g.AdvanceX, g.Y + g.AdvanceY, g.Size, code.IsWordSpace || code.Text == " ")
        {
            AscentX = g.SideAX, AscentY = g.SideAY, DescentX = g.SideBX, DescentY = g.SideBY,
            FontName = text.Font?.Name ?? "",
            Color = text.RenderingMode is PdfTextRenderingMode.Stroke or PdfTextRenderingMode.StrokeClip ? _paint.Stroke : _paint.Fill,
            Mode = text.RenderingMode,
            Vertical = true,
        });
        text.Tm = PdfMatrix.Translation(0, g.TextAdvance).Multiply(text.Tm);
    }

    private void Emit(TextState text, in PdfMatrix ctm, string glyphText, double width, bool isWordSpace)
    {
        var g = GlyphPlacement.Horizontal(text, ctm, width, isWordSpace);
        var piece = new PositionedText(glyphText, g.X, g.Y, g.X + g.AdvanceX, g.Y + g.AdvanceY, g.Size, isWordSpace || glyphText == " ")
        {
            AscentX = g.SideAX, AscentY = g.SideAY, DescentX = g.SideBX, DescentY = g.SideBY,
            FontName = text.Font?.Name ?? "",
            Color = text.RenderingMode is PdfTextRenderingMode.Stroke or PdfTextRenderingMode.StrokeClip ? _paint.Stroke : _paint.Fill,
            Mode = text.RenderingMode,
        };
        Add(piece);
        text.Tm = PdfMatrix.Translation(g.TextAdvance * text.HorizontalScale, 0).Multiply(text.Tm);
    }

    private void Add(in PositionedText piece)
    {
        if (Marked is null)
            output.Add(piece);
        else if (CurrentMcid >= 0)
            Marked.Add(CurrentMcid, piece);
    }
}
