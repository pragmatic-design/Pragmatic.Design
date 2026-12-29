using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering;

/// <summary>
///     Draws a page's content (ISO 32000-1 §8) onto an image: the graphics state and its stack, paths filled, stroked and
///     used as clips, every colour space, shadings and tiling and shading patterns, constant alpha and line parameters from
///     an ExtGState, image XObjects and inline images, form XObjects through their matrix and bounding box, text in every
///     rendering mode through its font's outlines or Type 3 procedures, blend modes, soft masks and transparency groups, and
///     optional content as the document's default configuration shows it.
///     The content interpreted, forms included each time they are drawn, counts against the decoded-length limit, and the
///     clock is checked as it goes.
/// </summary>
internal sealed partial class ContentRenderer(PdfDocumentReader reader, PixelBuffer target)
{
    private const int MaxFormDepth = 12;
    private const int MaxStateDepth = 256;
    private const int MaxOperands = 32;
    private const int OperatorsBetweenClockChecks = 4096;

    // The forms being drawn, shared with the renderer drawing a soft mask's group: a form reached again inside itself is
    // not drawn there.
    private HashSet<PdfReference> _forms = [];
    private readonly List<PdfObject> _operands = new(8);
    private readonly float[] _numbers = new float[MaxOperands];
    private RenderState _state = new();
    private long _interpreted;
    private int _operators;

    /// <summary>Draws <paramref name="content" /> under <paramref name="resources" />, user space mapped to the image by <paramref name="ctm" />.</summary>
    public void Render(ReadOnlyMemory<byte> content, PdfDictionary? resources, Matrix3x2 ctm)
    {
        _state.Ctm = _baseCtm = ctm;
        try
        {
            Run(content, resources, 0);
        }
        finally
        {
            ClipChain.ReleaseUpTo(_state.Clip, null);
            ReleaseScratch();
        }
    }

    private void Run(ReadOnlyMemory<byte> content, PdfDictionary? resources, int depth)
    {
        _interpreted += content.Length;
        reader.Budget.CheckContentLength(_interpreted);

        var data = content.Span;
        var parser = new PdfObjectParser(content, reader);
        var saved = new Stack<RenderState>();
        var skippedSaves = 0;
        var position = 0;
        try
        {
            while (true)
            {
                var lexer = new PdfLexer(data, position);
                var token = lexer.Next();
                if (token.Kind == PdfTokenKind.EndOfInput)
                    break;
                if (token.Kind != PdfTokenKind.Keyword || lexer.KeywordIs(token, "true"u8) || lexer.KeywordIs(token, "false"u8) || lexer.KeywordIs(token, "null"u8))
                {
                    _operands.Add(parser.Parse(ref position));
                    if (_operands.Count > MaxOperands)
                        _operands.RemoveAt(0);
                    continue;
                }

                if (++_operators % OperatorsBetweenClockChecks == 0)
                    reader.Budget.CheckTime();
                position = lexer.Position;
                var op = data.Slice(token.Start, token.Length);
                if (op.SequenceEqual("q"u8))
                {
                    if (saved.Count < MaxStateDepth)
                        saved.Push(_state.Clone());
                    else
                        skippedSaves++;
                }
                else if (op.SequenceEqual("Q"u8))
                {
                    if (skippedSaves > 0)
                        skippedSaves--;
                    else if (saved.Count > 0)
                        Restore(saved.Pop());
                }
                else if (op.SequenceEqual("BI"u8))
                {
                    position = InlineImage(data, content, position, resources);
                }
                else
                {
                    Operator(op, resources, depth);
                }

                _operands.Clear();
            }
        }
        finally
        {
            // Saves the content left unrestored end with it. A form's own changes outside any save are undone by DrawForm,
            // which saves the state around it.
            while (saved.Count > 0)
                Restore(saved.Pop());
            _path = new VectorPath();
        }
    }

    private void Restore(RenderState state)
    {
        ClipChain.ReleaseUpTo(_state.Clip, state.Clip);
        _state = state;
    }

    private void Operator(ReadOnlySpan<byte> op, PdfDictionary? resources, int depth)
    {
        if (PathOperator(op) || ColourOperator(op, resources) || TextOperator(op, resources, depth) || MarkedOperator(op, resources))
            return;
        switch (op)
        {
            case [(byte)'c', (byte)'m'] when Floats(6):
                var m = new Matrix3x2(_numbers[0], _numbers[1], _numbers[2], _numbers[3], _numbers[4], _numbers[5]);
                _state.Ctm = m * _state.Ctm;
                break;
            case [(byte)'w'] when Floats(1):
                _state.LineWidth = Math.Abs(_numbers[0]);
                break;
            case [(byte)'J'] when Floats(1):
                _state.Cap = CapOf(_numbers[0]);
                break;
            case [(byte)'j'] when Floats(1):
                _state.Join = JoinOf(_numbers[0]);
                break;
            case [(byte)'M'] when Floats(1):
                _state.MiterLimit = Math.Max(1f, _numbers[0]);
                break;
            case [(byte)'d']:
                if (_operands.Count >= 2 && _operands[^2] is PdfArray dashes && _operands[^1] is PdfNumber phase)
                    SetDashes(dashes, phase.Value);
                break;
            case [(byte)'g', (byte)'s']:
                if (_operands.Count > 0 && _operands[^1] is PdfName name)
                    ExtendedState(resources, name.Value);
                break;
            case [(byte)'s', (byte)'h']:
                if (_operands.Count > 0 && _operands[^1] is PdfName shading)
                    PaintShading(resources, shading.Value);
                break;
            case [(byte)'D', (byte)'o']:
                if (_operands.Count > 0 && _operands[^1] is PdfName xobject)
                    DrawXObject(resources, xobject.Value, depth);
                break;
        }
    }

    private void SetDashes(PdfArray array, double phase)
    {
        var dashes = new float[array.Count];
        var total = 0f;
        for (var i = 0; i < dashes.Length; i++)
        {
            var value = reader.Resolve(array[i]) is PdfNumber n ? (float)n.Value : -1f;
            if (!(value >= 0) || !float.IsFinite(value))
                return; // a pattern with a negative length is an error; the line stays as it was
            dashes[i] = value;
            total += value;
        }

        _state.Dashes = total > 0 ? dashes : [];
        _state.DashPhase = double.IsFinite(phase) ? (float)phase : 0f;
    }

    private static LineCap CapOf(float value) => (int)value switch
    {
        1 => LineCap.Round,
        2 => LineCap.Square,
        _ => LineCap.Butt,
    };

    private static LineJoin JoinOf(float value) => (int)value switch
    {
        1 => LineJoin.Round,
        2 => LineJoin.Bevel,
        _ => LineJoin.Miter,
    };

    /// <summary>
    ///     The last <paramref name="count" /> operands, before the last <paramref name="skip" />, as finite floats in
    ///     <see cref="_numbers" />; false when there are fewer or one is not.
    /// </summary>
    private bool Floats(int count, int skip = 0)
    {
        if (_operands.Count < count + skip)
            return false;
        for (var i = 0; i < count; i++)
        {
            if (_operands[_operands.Count - skip - count + i] is not PdfNumber number)
                return false;
            var value = (float)number.Value;
            if (!float.IsFinite(value))
                return false;
            _numbers[i] = value;
        }

        return true;
    }

    /// <summary>The clip of the current state as a mask, null for the whole image.</summary>
    private ClipMask? Clip => _state.Clip?.Mask;
}
