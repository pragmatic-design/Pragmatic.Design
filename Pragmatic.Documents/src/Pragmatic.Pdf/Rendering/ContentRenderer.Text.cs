using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Rendering.Fonts;

namespace Pragmatic.Pdf.Rendering;

internal sealed partial class ContentRenderer
{
    private readonly Dictionary<PdfDictionary, RenderFont> _fonts = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<PdfStream> _glyphProcedures = new(ReferenceEqualityComparer.Instance);
    private Matrix3x2 _textMatrix = Matrix3x2.Identity;
    private Matrix3x2 _lineMatrix = Matrix3x2.Identity;
    private VectorPath _textClip = new();
    private bool _textClips;

    /// <summary>Text objects (§9.4), the text state (§9.3), positioning and showing; false for any other operator.</summary>
    private bool TextOperator(ReadOnlySpan<byte> op, PdfDictionary? resources, int depth)
    {
        switch (op)
        {
            case [(byte)'B', (byte)'T']:
                _textMatrix = _lineMatrix = Matrix3x2.Identity;
                _textClip = new VectorPath();
                _textClips = false;
                return true;
            case [(byte)'E', (byte)'T']:
                // The glyphs shown in a clipping mode become the clip at the end of the object (§9.3.6).
                if (_textClips)
                    _state.Clip = new ClipChain(_state.Clip, _textClip, FillRule.NonZero, target.Width, target.Height);
                _textClip = new VectorPath();
                _textClips = false;
                return true;
            case [(byte)'T', (byte)'f']:
                if (_operands.Count >= 2 && _operands[^1] is PdfNumber size && _operands[^2] is PdfName name && float.IsFinite((float)size.Value))
                {
                    _state.Font = FontFor(resources, name.Value);
                    _state.FontSize = (float)size.Value;
                }

                return true;
            case [(byte)'T', (byte)'c'] when Floats(1):
                _state.CharSpacing = _numbers[0];
                return true;
            case [(byte)'T', (byte)'w'] when Floats(1):
                _state.WordSpacing = _numbers[0];
                return true;
            case [(byte)'T', (byte)'z'] when Floats(1):
                _state.HorizontalScale = _numbers[0] / 100;
                return true;
            case [(byte)'T', (byte)'L'] when Floats(1):
                _state.Leading = _numbers[0];
                return true;
            case [(byte)'T', (byte)'s'] when Floats(1):
                _state.Rise = _numbers[0];
                return true;
            case [(byte)'T', (byte)'r'] when Floats(1):
                if (_numbers[0] is >= 0 and <= 7)
                    _state.RenderMode = (int)_numbers[0];
                return true;
            case [(byte)'T', (byte)'d'] when Floats(2):
                NextLine(_numbers[0], _numbers[1]);
                return true;
            case [(byte)'T', (byte)'D'] when Floats(2):
                _state.Leading = -_numbers[1];
                NextLine(_numbers[0], _numbers[1]);
                return true;
            case [(byte)'T', (byte)'m'] when Floats(6):
                _textMatrix = _lineMatrix = new Matrix3x2(_numbers[0], _numbers[1], _numbers[2], _numbers[3], _numbers[4], _numbers[5]);
                return true;
            case [(byte)'T', (byte)'*']:
                NextLine(0, -_state.Leading);
                return true;
            case [(byte)'T', (byte)'j']:
                if (_operands.Count > 0 && _operands[^1] is PdfString shown)
                    Show(shown.Bytes.Span, resources, depth);
                return true;
            case [(byte)'\'']:
                NextLine(0, -_state.Leading);
                if (_operands.Count > 0 && _operands[^1] is PdfString nextLine)
                    Show(nextLine.Bytes.Span, resources, depth);
                return true;
            case [(byte)'"']:
                if (_operands.Count >= 3 && _operands[^3] is PdfNumber aw && _operands[^2] is PdfNumber ac && _operands[^1] is PdfString spaced)
                {
                    _state.WordSpacing = (float)aw.Value;
                    _state.CharSpacing = (float)ac.Value;
                    NextLine(0, -_state.Leading);
                    Show(spaced.Bytes.Span, resources, depth);
                }

                return true;
            case [(byte)'T', (byte)'J']:
                if (_operands.Count > 0 && _operands[^1] is PdfArray array)
                    ShowArray(array, resources, depth);
                return true;
            default:
                return false;
        }
    }

    private void NextLine(float tx, float ty)
    {
        _lineMatrix = Matrix3x2.CreateTranslation(tx, ty) * _lineMatrix;
        _textMatrix = _lineMatrix;
    }

    private RenderFont? FontFor(PdfDictionary? resources, string name)
    {
        if (reader.Get<PdfDictionary>(resources, "Font") is not { } fonts || reader.Resolve(fonts[name]) is not PdfDictionary font)
            return null;
        if (!_fonts.TryGetValue(font, out var loaded))
        {
            loaded = RenderFontLoader.Load(reader, font);
            _fonts[font] = loaded;
        }

        return loaded;
    }

    private void ShowArray(PdfArray array, PdfDictionary? resources, int depth)
    {
        for (var i = 0; i < array.Count; i++)
        {
            switch (reader.Resolve(array[i]))
            {
                case PdfString shown:
                    Show(shown.Bytes.Span, resources, depth);
                    break;
                case PdfNumber adjustment when double.IsFinite(adjustment.Value):
                    // Thousandths of text space, subtracted from the position: a positive number moves back.
                    var by = -(float)adjustment.Value / 1000 * _state.FontSize;
                    _textMatrix = (_state.Font?.IsVertical == true
                        ? Matrix3x2.CreateTranslation(0, by)
                        : Matrix3x2.CreateTranslation(by * _state.HorizontalScale, 0)) * _textMatrix;
                    break;
            }
        }
    }

    // Each code drawn where the text matrix puts it (§9.4.4), then the matrix moved past it. The glyphs of one string are
    // gathered and painted together: filled in device space, stroked in user space so the line width follows the matrix,
    // and kept for the clip when the mode asks for it.
    private void Show(ReadOnlySpan<byte> bytes, PdfDictionary? resources, int depth)
    {
        if (_state.Font is not { } font || bytes.IsEmpty)
            return;
        var mode = _state.RenderMode;
        var fill = mode is 0 or 2 or 4 or 6;
        var stroke = mode is 1 or 2 or 5 or 6;
        var clip = mode >= 4;
        if (clip)
            _textClips = true;
        var devicePath = fill || clip ? new VectorPath() : null;
        var userPath = stroke ? new VectorPath() : null;
        var size = _state.FontSize;
        var scale = _state.HorizontalScale;

        while (!bytes.IsEmpty)
        {
            var taken = Math.Clamp(font.NextCode(bytes, out var code), 1, bytes.Length);
            var placed = new Matrix3x2(size * scale, 0, 0, size, 0, _state.Rise) * _textMatrix;
            var (verticalAdvance, origin) = font.IsVertical ? font.Vertical(code) : default;
            if (font.IsVertical)
                placed = Matrix3x2.CreateTranslation(-origin.X, -origin.Y) * new Matrix3x2(size, 0, 0, size, 0, 0) * _textMatrix;

            switch (font)
            {
                case OutlineFont outlines:
                    if (devicePath is not null)
                        outlines.AppendGlyph(code, devicePath, placed * _state.Ctm);
                    if (userPath is not null)
                        outlines.AppendGlyph(code, userPath, placed);
                    break;
                case Type3Font type3 when mode is not (3 or 7):
                    DrawGlyphProcedure(type3, code, placed, resources, depth);
                    break;
            }

            var spacing = _state.CharSpacing + (taken == 1 && code == 32 ? _state.WordSpacing : 0);
            _textMatrix = (font.IsVertical
                ? Matrix3x2.CreateTranslation(0, verticalAdvance * size + spacing)
                : Matrix3x2.CreateTranslation((font.Width(code) * size + spacing) * scale, 0)) * _textMatrix;
            bytes = bytes[taken..];
        }

        if (fill && devicePath is { IsEmpty: false } && _state.FillSpace.Kind != RenderColourSpaceKind.Pattern)
            ImageDrawing.Fill(target, devicePath, _state.FillColour, FillRule.NonZero, opacity: _state.FillAlpha, clip: Clip);
        if (userPath is { IsEmpty: false } && _state.StrokeSpace.Kind != RenderColourSpaceKind.Pattern)
            Stroke(userPath);
        if (clip && devicePath is { IsEmpty: false })
            _textClip.Append(devicePath, Matrix3x2.Identity);
    }

    // A Type 3 glyph is a content stream run through the font matrix into text space, with the graphics state and the text
    // matrices put back afterwards. A procedure that shows its own glyph, directly or through another, is not run again.
    private void DrawGlyphProcedure(Type3Font font, int code, Matrix3x2 placed, PdfDictionary? resources, int depth)
    {
        if (font.ProcedureOf(code) is not { } procedure || depth >= MaxFormDepth || !_glyphProcedures.Add(procedure))
            return;
        var saved = _state.Clone();
        var (textMatrix, lineMatrix, textClip, textClips, path) = (_textMatrix, _lineMatrix, _textClip, _textClips, _path);
        try
        {
            _state.Ctm = font.FontMatrix * placed * _state.Ctm;
            _path = new VectorPath();
            Run(procedure.Decode(), font.Resources ?? resources, depth + 1);
        }
        finally
        {
            Restore(saved);
            (_textMatrix, _lineMatrix, _textClip, _textClips, _path) = (textMatrix, lineMatrix, textClip, textClips, path);
            _glyphProcedures.Remove(procedure);
        }
    }
}
