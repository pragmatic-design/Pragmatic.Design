using Pragmatic.Pdf.Extraction;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Rendering;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Redaction;

/// <summary>
///     Redacts one content stream in two passes. The first walks its operators keeping the state that places what they draw
///     (the transformation and its stack, the text state, the path being built, marked content) and, for each operator that
///     draws something under an area, records what replaces it: a text show split around the glyphs removed, with offsets so
///     the rest keep their places; a path without its subpaths inside an area, clipped at the edge of those that cross one; an
///     image or a form written again, redacted. The second writes the operators, each as it was or as replaced. When hidden
///     layers are removed, content marked with a hidden optional content group is treated as under an area everywhere.
/// </summary>
internal sealed partial class ContentRedactor
{
    private const int MaxFormDepth = 12;
    private const int MaxStateDepth = 256;

    private readonly RedactionContext _context;
    private readonly PdfDocumentReader _reader;
    private readonly PdfDictionary? _resources;
    private readonly int _depth;
    private readonly HashSet<PdfReference> _forms;
    private readonly List<(int Start, int End)> _ops = [];
    private readonly Dictionary<int, byte[]> _replacements = [];
    private readonly ContentOperands _operands = new();
    private readonly List<DecodedCode> _codes = new(64);
    private readonly Stack<(PdfMatrix Ctm, TextState Text)> _stack = new();
    private readonly TextState _text = new();
    private PdfDictionary? _addedXObjects;
    private PdfMatrix _ctm;

    private ContentRedactor(RedactionContext context, PdfDictionary? resources, in PdfMatrix initial, int depth, HashSet<PdfReference> forms)
    {
        _context = context;
        _reader = context.Reader;
        _resources = resources;
        _ctm = initial;
        _depth = depth;
        _forms = forms;
    }

    /// <summary>
    ///     Redacts <paramref name="content" />, drawn under <paramref name="resources" /> with <paramref name="initial" /> mapping
    ///     its space to the page's default space. Null when nothing in it changes, and always when checking.
    /// </summary>
    public static RedactedContent? Run(RedactionContext context, ReadOnlyMemory<byte> content, PdfDictionary? resources, in PdfMatrix initial, int depth, HashSet<PdfReference> forms)
    {
        var redactor = new ContentRedactor(context, resources, initial, depth, forms);
        redactor.Walk(content);
        return redactor._replacements.Count == 0 || context.Checking ? null : redactor.Write(content.Span);
    }

    private void Walk(ReadOnlyMemory<byte> content)
    {
        var data = content.Span;
        var parser = new PdfObjectParser(content, _reader);
        var position = 0;
        var start = -1;
        while (true)
        {
            var lexer = new PdfLexer(data, position);
            var token = lexer.Next();
            if (token.Kind == PdfTokenKind.EndOfInput)
                break;
            if (start < 0)
                start = token.Start;
            if (token.Kind != PdfTokenKind.Keyword || lexer.KeywordIs(token, "true"u8) || lexer.KeywordIs(token, "false"u8) || lexer.KeywordIs(token, "null"u8))
            {
                _operands.Read(token, ref lexer, parser, ref position);
                continue;
            }

            position = lexer.Position;
            var op = data.Slice(token.Start, token.Length);
            var ordinal = _ops.Count;
            _ops.Add((start, position));
            if (op.SequenceEqual("BI"u8))
            {
                position = InlineImageReader.Read(_reader, content, position, _resources, out var image);
                _ops[ordinal] = (start, position);
                if (image is not null)
                    InlineImage(ordinal, image);
            }
            else
            {
                Operator(op, ordinal, data);
            }

            _operands.Clear();
            start = -1;
        }
    }

    private void Operator(ReadOnlySpan<byte> op, int ordinal, ReadOnlySpan<byte> data)
    {
        Span<double> n = stackalloc double[6];
        switch (op)
        {
            case [(byte)'q']:
                if (_stack.Count < MaxStateDepth)
                    _stack.Push((_ctm, _text.CloneParameters()));
                break;
            case [(byte)'Q']:
                if (_stack.Count > 0)
                {
                    var (ctm, text) = _stack.Pop();
                    _ctm = ctm;
                    _text.RestoreParameters(text);
                }

                break;
            case [(byte)'c', (byte)'m'] when _operands.TryNumbers(n):
                _ctm = new PdfMatrix(n[0], n[1], n[2], n[3], n[4], n[5]).Multiply(_ctm);
                break;
            case [(byte)'B', (byte)'T']:
                _text.Tm = _text.Tlm = PdfMatrix.Identity;
                break;
            case [(byte)'T', (byte)'f']:
                if (_operands.TryNumber(1, out var size) && _operands.Name(2) is { } fontName)
                {
                    _text.Size = size;
                    _text.Font = FontFor(fontName);
                }

                break;
            case [(byte)'T', (byte)'d'] when _operands.TryNumbers(n[..2]):
                _text.NextLine(n[0], n[1]);
                break;
            case [(byte)'T', (byte)'D'] when _operands.TryNumbers(n[..2]):
                _text.Leading = -n[1];
                _text.NextLine(n[0], n[1]);
                break;
            case [(byte)'T', (byte)'m'] when _operands.TryNumbers(n):
                _text.Tm = _text.Tlm = new PdfMatrix(n[0], n[1], n[2], n[3], n[4], n[5]);
                break;
            case [(byte)'T', (byte)'*']:
                _text.NextLine(0, -_text.Leading);
                break;
            case [(byte)'T', (byte)'L'] when _operands.TryNumber(1, out var leading):
                _text.Leading = leading;
                break;
            case [(byte)'T', (byte)'c'] when _operands.TryNumber(1, out var charSpacing):
                _text.CharSpacing = charSpacing;
                break;
            case [(byte)'T', (byte)'w'] when _operands.TryNumber(1, out var wordSpacing):
                _text.WordSpacing = wordSpacing;
                break;
            case [(byte)'T', (byte)'z'] when _operands.TryNumber(1, out var scale):
                _text.HorizontalScale = scale / 100;
                break;
            case [(byte)'T', (byte)'s'] when _operands.TryNumber(1, out var rise):
                _text.Rise = rise;
                break;
            case [(byte)'T', (byte)'j'] or [(byte)'T', (byte)'J'] or [(byte)'\''] or [(byte)'"']:
                Show(op, ordinal, data);
                break;
            case [(byte)'D', (byte)'o']:
                if (_operands.Name(1) is { } xobject)
                    DrawXObject(xobject, ordinal);
                break;
            case [(byte)'s', (byte)'h']:
                Shading(ordinal, data);
                break;
            case [(byte)'B', (byte)'M', (byte)'C'] or [(byte)'B', (byte)'D', (byte)'C'] or [(byte)'E', (byte)'M', (byte)'C']:
                MarkedContent(op, ordinal);
                break;
            default:
                PathOperator(op, ordinal, data);
                break;
        }
    }

    private FontDecoder? FontFor(string name)
    {
        if (_reader.Get<PdfDictionary>(_resources, "Font") is not { } fonts || _reader.Resolve(fonts[name]) is not PdfDictionary font)
            return null;
        if (!_reader.TextFonts.TryGetValue(font, out var decoder))
        {
            decoder = new FontDecoder(_reader, font);
            _reader.TextFonts[font] = decoder;
        }

        return decoder;
    }

    /// <summary>The operators written, each as it was or as its replacement says, one to a line; and the resources with what was added.</summary>
    private RedactedContent Write(ReadOnlySpan<byte> data)
    {
        using var output = new PooledByteWriter(data.Length + 256);
        for (var i = 0; i < _ops.Count; i++)
        {
            if (_replacements.TryGetValue(i, out var replacement))
            {
                ContentBytes.Raw(output, replacement);
            }
            else
            {
                var (start, end) = _ops[i];
                ContentBytes.Raw(output, data[start..end]);
            }

            ContentBytes.Raw(output, "\n"u8);
        }

        return new RedactedContent(output.WrittenSpan.ToArray(), Resources());
    }

    /// <summary>
    ///     The resources as given, or a copy whose XObjects name the redacted images and forms, and no longer name those the
    ///     content drew only where it now draws a redacted one or nothing.
    /// </summary>
    private PdfDictionary? Resources()
    {
        _replacedXObjects.ExceptWith(_keptXObjects);
        if (_addedXObjects is null && _replacedXObjects.Count == 0)
            return _resources;
        var resources = new PdfDictionary();
        if (_resources is not null)
        {
            foreach (var (key, value) in _resources.Entries)
                resources.Set(key, value);
        }

        var xobjects = new PdfDictionary();
        if (_reader.Get<PdfDictionary>(_resources, "XObject") is { } existing)
        {
            foreach (var (key, value) in existing.Entries)
            {
                if (!_replacedXObjects.Contains(key.Value))
                    xobjects.Set(key, value);
            }
        }

        if (_addedXObjects is not null)
        {
            foreach (var (key, value) in _addedXObjects.Entries)
                xobjects.Set(key, value);
        }

        return resources.Set("XObject", xobjects);
    }

    /// <summary>A name no XObject of these resources has, for <paramref name="reference" />.</summary>
    private string AddXObject(PdfReference reference)
    {
        _addedXObjects ??= new PdfDictionary();
        var existing = _reader.Get<PdfDictionary>(_resources, "XObject");
        var next = _addedXObjects.Count;
        string name;
        do
            name = "PragmaticRedacted" + next++.ToString(System.Globalization.CultureInfo.InvariantCulture);
        while (existing?[name] is not null || _addedXObjects[name] is not null);
        _addedXObjects.Set(name, reference);
        return name;
    }

    private static byte[] Bytes(string text)
    {
        var bytes = new byte[text.Length];
        for (var i = 0; i < text.Length; i++)
            bytes[i] = (byte)text[i];
        return bytes;
    }
}
