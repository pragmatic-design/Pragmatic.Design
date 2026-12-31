using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Rendering;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     Walks a page's content (ISO 32000-1 §8.2, §9.4) keeping the graphics and text state that place text: the
///     transformation matrix and its stack, the text and line matrices, font, size, character and word spacing, horizontal
///     scale, rise, rendering mode, and the fill and stroke colours text is painted with. Form XObjects are followed with
///     their matrix and resources; inline images are skipped; everything else that paints is ignored. The content
///     interpreted, forms included each time they are drawn, counts against the decoded-length limit, and the clock is
///     checked as it goes.
/// </summary>
internal sealed partial class ContentTextCollector(PdfDocumentReader reader, ITextSink output)
{
    private const int MaxFormDepth = 12;
    private const int MaxStateDepth = 256;
    private const int OperatorsBetweenClockChecks = 4096;

    private readonly List<DecodedCode> _codes = new(64);
    private readonly List<ContentOperands> _operands = [];
    private readonly HashSet<PdfReference> _forms = [];
    private readonly List<int> _marks = [];
    private long _interpreted;
    private int _operators;
    private int _unmatchedMarks;

    /// <summary>
    ///     When set, the text goes here with the MCID it is marked with (ISO 32000-1 §14.6), and not to the assembler; text
    ///     outside marked content or inside an artifact goes nowhere.
    /// </summary>
    public MarkedGlyphs? Marked { get; init; }

    /// <summary>The MCID of the innermost marked content that has one, or -1 outside any and inside an artifact.</summary>
    private int CurrentMcid => _marks.Count > 0 ? _marks[^1] : -1;

    /// <summary>Collects the text of a page: its content stream or streams, under its resources.</summary>
    public void CollectPage(PdfPage page)
    {
        var resources = reader.Resolve(page.Attribute("Resources")) as PdfDictionary;
        _paint = PaintState.Initial;
        using var content = PdfPageContent.ReadPooled(reader, page); // nothing the walk makes keeps a view of the content
        Run(content.Memory, resources, PdfMatrix.Identity, 0);
    }

    private void Run(ReadOnlyMemory<byte> content, PdfDictionary? resources, PdfMatrix initial, int depth)
    {
        _interpreted += content.Length;
        reader.Budget.CheckContentLength(_interpreted);

        var data = content.Span;
        var parser = new PdfObjectParser(content, reader);
        if (depth == _operands.Count)
            _operands.Add(new ContentOperands()); // one a depth: a form runs while its caller's operands wait for the next operator
        var operands = _operands[depth];
        operands.Clear();
        var stack = new Stack<(PdfMatrix Ctm, TextState Text, PaintState Paint)>();
        var ctm = initial;
        var text = new TextState();
        var position = 0;

        while (true)
        {
            var lexer = new PdfLexer(data, position);
            var token = lexer.Next();
            if (token.Kind == PdfTokenKind.EndOfInput)
                break;
            if (token.Kind != PdfTokenKind.Keyword || lexer.KeywordIs(token, "true"u8) || lexer.KeywordIs(token, "false"u8) || lexer.KeywordIs(token, "null"u8))
            {
                operands.Read(token, ref lexer, parser, ref position);
                continue;
            }

            if (++_operators % OperatorsBetweenClockChecks == 0)
                reader.Budget.CheckTime();
            position = lexer.Position;
            var op = data.Slice(token.Start, token.Length);
            switch (op.Length)
            {
                case 1:
                    switch (op[0])
                    {
                        case (byte)'q':
                            if (stack.Count < MaxStateDepth)
                                stack.Push((ctm, text.CloneParameters(), _paint));
                            break;
                        case (byte)'Q':
                            if (stack.Count > 0)
                            {
                                var (savedCtm, savedText, savedPaint) = stack.Pop();
                                ctm = savedCtm;
                                text.RestoreParameters(savedText);
                                _paint = savedPaint;
                            }

                            break;
                        case (byte)'g' or (byte)'G':
                            DeviceColour(op[0] == (byte)'G', RenderColourSpace.DeviceGray, operands);
                            break;
                        case (byte)'k' or (byte)'K':
                            DeviceColour(op[0] == (byte)'K', RenderColourSpace.DeviceCmyk, operands);
                            break;
                        case (byte)'\'':
                            text.NextLine(0, -text.Leading);
                            Show(text, ctm, operands, data);
                            break;
                        case (byte)'"':
                            if (operands.TryNumber(3, out var aw) && operands.TryNumber(2, out var ac))
                            {
                                text.WordSpacing = aw;
                                text.CharSpacing = ac;
                            }

                            text.NextLine(0, -text.Leading);
                            Show(text, ctm, operands, data);
                            break;
                    }

                    break;
                case 2:
                    Operator(op, operands, text, ref ctm, resources, depth, data, ref position);
                    break;
                case 3:
                    if (op[0] is (byte)'s' or (byte)'S' && op[1] is (byte)'c' or (byte)'C' && op[2] is (byte)'n' or (byte)'N')
                        SetComponents(op[0] == (byte)'S', operands);
                    else
                        MarkedContent(op, operands, resources);
                    break;
            }

            operands.Clear();
        }
    }

    private void Operator(ReadOnlySpan<byte> op, ContentOperands operands, TextState text, ref PdfMatrix ctm, PdfDictionary? resources, int depth, ReadOnlySpan<byte> data, ref int position)
    {
        Span<double> n = stackalloc double[6];
        switch ((char)op[0], (char)op[1])
        {
            case ('c', 'm') when operands.TryNumbers(n):
                ctm = new PdfMatrix(n[0], n[1], n[2], n[3], n[4], n[5]).Multiply(ctm);
                break;
            case ('B', 'T'):
                text.Tm = text.Tlm = PdfMatrix.Identity;
                break;
            case ('T', 'f'):
                if (operands.TryNumber(1, out var size) && operands.Name(2) is { } fontName)
                {
                    text.Size = size;
                    text.Font = FontFor(resources, fontName);
                }

                break;
            case ('T', 'd') when operands.TryNumbers(n[..2]):
                text.NextLine(n[0], n[1]);
                break;
            case ('T', 'D') when operands.TryNumbers(n[..2]):
                text.Leading = -n[1];
                text.NextLine(n[0], n[1]);
                break;
            case ('T', 'm') when operands.TryNumbers(n):
                text.Tm = text.Tlm = new PdfMatrix(n[0], n[1], n[2], n[3], n[4], n[5]);
                break;
            case ('T', '*'):
                text.NextLine(0, -text.Leading);
                break;
            case ('T', 'L') when operands.TryNumber(1, out var leading):
                text.Leading = leading;
                break;
            case ('T', 'c') when operands.TryNumber(1, out var charSpacing):
                text.CharSpacing = charSpacing;
                break;
            case ('T', 'w') when operands.TryNumber(1, out var wordSpacing):
                text.WordSpacing = wordSpacing;
                break;
            case ('T', 'z') when operands.TryNumber(1, out var scale):
                text.HorizontalScale = scale / 100;
                break;
            case ('T', 's') when operands.TryNumber(1, out var rise):
                text.Rise = rise;
                break;
            case ('T', 'r') when operands.TryNumber(1, out var mode) && mode is >= 0 and <= 7:
                text.RenderingMode = (PdfTextRenderingMode)(int)mode;
                break;
            case ('r', 'g'):
                DeviceColour(false, RenderColourSpace.DeviceRgb, operands);
                break;
            case ('R', 'G'):
                DeviceColour(true, RenderColourSpace.DeviceRgb, operands);
                break;
            case ('c', 's'):
                SetSpace(false, operands, resources);
                break;
            case ('C', 'S'):
                SetSpace(true, operands, resources);
                break;
            case ('s', 'c'):
                SetComponents(false, operands);
                break;
            case ('S', 'C'):
                SetComponents(true, operands);
                break;
            case ('T', 'j'):
                Show(text, ctm, operands, data);
                break;
            case ('T', 'J'):
                if (operands.Count > 0 && operands[1].Kind == PdfTokenKind.ArrayOpen)
                    ShowArray(text, ctm, operands, operands[1], data);
                break;
            case ('D', 'o'):
                if (operands.Name(1) is { } xobject)
                    DrawForm(resources, xobject, ctm, depth);
                break;
            case ('B', 'I'):
                position = SkipInlineImage(data, position);
                break;
        }
    }

    /// <summary>
    ///     <c>BMC</c> and <c>BDC</c> open marked content, which inherits the enclosing MCID unless its properties (inline, or
    ///     named in the resources' <c>/Properties</c>) give one; an <c>Artifact</c> is no content of the structure. <c>EMC</c>
    ///     closes the innermost.
    /// </summary>
    private void MarkedContent(ReadOnlySpan<byte> op, ContentOperands operands, PdfDictionary? resources)
    {
        if (op.SequenceEqual("EMC"u8))
        {
            if (_unmatchedMarks > 0)
                _unmatchedMarks--;
            else if (_marks.Count > 0)
                _marks.RemoveAt(_marks.Count - 1);
            return;
        }

        var bdc = op.SequenceEqual("BDC"u8);
        if (!bdc && !op.SequenceEqual("BMC"u8))
            return;
        if (_marks.Count >= MaxStateDepth)
        {
            _unmatchedMarks++;
            return;
        }

        var mcid = CurrentMcid;
        var tagAt = bdc ? 2 : 1;
        if (operands.Name(tagAt) == "Artifact")
            mcid = -1;
        else if (bdc && operands.Count >= 2)
        {
            var properties = operands.Object(1) switch
            {
                PdfDictionary inline => inline,
                PdfName name => reader.Resolve(reader.Get<PdfDictionary>(resources, "Properties")?[name.Value]) as PdfDictionary,
                _ => null,
            };
            if (reader.Resolve(properties?["MCID"]) is PdfNumber { Value: >= 0 and <= int.MaxValue } number)
                mcid = (int)number.Value;
        }

        _marks.Add(mcid);
    }

    private FontDecoder? FontFor(PdfDictionary? resources, string name)
    {
        if (reader.Get<PdfDictionary>(resources, "Font") is not { } fonts || reader.Resolve(fonts[name]) is not PdfDictionary font)
            return null;
        if (!reader.TextFonts.TryGetValue(font, out var decoder))
        {
            decoder = new FontDecoder(reader, font);
            reader.TextFonts[font] = decoder;
        }

        return decoder;
    }

    private void DrawForm(PdfDictionary? resources, string name, in PdfMatrix ctm, int depth)
    {
        if (depth >= MaxFormDepth || reader.Get<PdfDictionary>(resources, "XObject") is not { } xobjects)
            return;
        var reference = xobjects[name] is PdfIndirect indirect ? indirect.Reference : default;
        if (reader.Resolve(xobjects[name]) is not PdfStream form || reader.Get<PdfName>(form, "Subtype")?.Value != "Form")
            return;
        if (reference != default && !_forms.Add(reference))
            return; // a form drawing itself, directly or through another
        var matrix = PdfMatrix.Identity;
        if (reader.Get<PdfArray>(form, "Matrix") is { Count: 6 } m)
        {
            var v = new double[6];
            for (var i = 0; i < 6; i++)
                v[i] = reader.Resolve(m[i]) is PdfNumber n ? n.Value : (i is 0 or 3 ? 1 : 0);
            matrix = new PdfMatrix(v[0], v[1], v[2], v[3], v[4], v[5]);
        }

        var formResources = reader.Get<PdfDictionary>(form, "Resources") ?? resources;
        var paint = _paint; // a form runs inside an implicit q and Q (§8.10.1)
        Run(form.Decode(), formResources, matrix.Multiply(ctm), depth + 1);
        _paint = paint;
        if (reference != default)
            _forms.Remove(reference);
    }

    /// <summary>Past an inline image: the dictionary up to <c>ID</c>, one whitespace, the data up to an <c>EI</c> standing alone.</summary>
    private static int SkipInlineImage(ReadOnlySpan<byte> data, int position)
    {
        var lexer = new PdfLexer(data, position);
        while (true)
        {
            var token = lexer.Next();
            if (token.Kind == PdfTokenKind.EndOfInput)
                return data.Length;
            if (lexer.KeywordIs(token, "ID"u8))
                break;
        }

        var at = lexer.Position + 1; // the single whitespace after ID
        while (at + 1 < data.Length)
        {
            if (data[at] == (byte)'E' && data[at + 1] == (byte)'I' && PdfLexer.IsWhitespace(data[at - 1])
                && (at + 2 >= data.Length || PdfLexer.IsWhitespace(data[at + 2]) || PdfLexer.IsDelimiter(data[at + 2])))
                return at + 2;
            at++;
        }

        return data.Length;
    }
}
