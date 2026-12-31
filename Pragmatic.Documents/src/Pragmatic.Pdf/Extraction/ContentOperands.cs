using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     The operands read since the last operator of a content stream, without an object for each: text is shown as numbers,
///     strings and arrays of them, a hundred thousand a document, and only a name or a dictionary is made into an object. A
///     string's bytes are decoded when it is shown, into a buffer kept for the next. The last 32 are kept, as no operator
///     takes more.
/// </summary>
internal sealed class ContentOperands
{
    private const int MaxOperands = 32;
    private const int MaxNames = 256; // a content naming more resources than this makes the rest each time it names them

    private readonly ContentOperand[] _operands = new ContentOperand[MaxOperands];
    private readonly Dictionary<string, PdfName> _names = new(StringComparer.Ordinal);
    private ContentOperand[] _items = new ContentOperand[64];
    private byte[] _bytes = new byte[256];
    private int _itemCount;

    public int Count { get; private set; }

    public void Clear()
    {
        Count = 0;
        _itemCount = 0;
    }

    /// <summary>Reads the operand whose token <paramref name="token" /> the lexer has just read at <paramref name="position" />, and moves past it.</summary>
    public void Read(PdfToken token, ref PdfLexer lexer, PdfObjectParser parser, ref int position)
    {
        ContentOperand operand;
        switch (token.Kind)
        {
            case PdfTokenKind.Number:
                operand = new ContentOperand(PdfTokenKind.Number, lexer.NumberValue(token), 0, 0, null);
                position = lexer.Position;
                break;
            case PdfTokenKind.LiteralString or PdfTokenKind.HexString:
                operand = new ContentOperand(token.Kind, 0, token.Start, token.Length, null);
                position = lexer.Position;
                break;
            case PdfTokenKind.Name:
                operand = new ContentOperand(PdfTokenKind.Keyword, 0, 0, 0, Name(token, ref lexer));
                position = lexer.Position;
                break;
            case PdfTokenKind.ArrayOpen:
                position = lexer.Position;
                operand = Array(lexer.Data, parser, ref position);
                break;
            default:
                operand = new ContentOperand(PdfTokenKind.Keyword, 0, 0, 0, parser.Parse(ref position));
                break;
        }

        if (Count == MaxOperands)
        {
            _operands.AsSpan(1).CopyTo(_operands);
            Count--;
        }

        _operands[Count++] = operand;
    }

    /// <summary>The operand <paramref name="fromEnd" /> places from the last, 1 being the last.</summary>
    public ref readonly ContentOperand this[int fromEnd] => ref _operands[Count - fromEnd];

    /// <summary>The number <paramref name="fromEnd" /> places from the last; false when there are fewer operands or it is not a number.</summary>
    public bool TryNumber(int fromEnd, out double value)
    {
        value = 0;
        if (fromEnd > Count || this[fromEnd].Kind != PdfTokenKind.Number)
            return false;
        value = this[fromEnd].Number;
        return true;
    }

    /// <summary>The last <c>values.Length</c> operands as numbers; false when there are fewer or one is not a number.</summary>
    public bool TryNumbers(Span<double> values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            if (!TryNumber(values.Length - i, out values[i]))
                return false;
        }

        return true;
    }

    /// <summary>The object <paramref name="fromEnd" /> places from the last: a number as one, a string or an array as null.</summary>
    public PdfObject? Object(int fromEnd)
    {
        if (fromEnd > Count)
            return null;
        ref readonly var operand = ref this[fromEnd];
        return operand.Kind == PdfTokenKind.Number ? PdfNumber.Of(operand.Number) : operand.Object;
    }

    /// <summary>The name <paramref name="fromEnd" /> places from the last; null when it is not one.</summary>
    public string? Name(int fromEnd) => fromEnd <= Count && this[fromEnd].Object is PdfName name ? name.Value : null;

    /// <summary>The items of an array operand.</summary>
    public ReadOnlySpan<ContentOperand> Items(in ContentOperand array) => _items.AsSpan(array.Start, array.Length);

    /// <summary>The bytes of a string operand, decoded into a buffer the next call reuses.</summary>
    public ReadOnlySpan<byte> Bytes(in ContentOperand text, ReadOnlySpan<byte> content)
    {
        if (_bytes.Length < text.Length)
            _bytes = new byte[Math.Max(text.Length, _bytes.Length * 2)];
        return _bytes.AsSpan(0, PdfLexer.Decode(text.Kind, content.Slice(text.Start, text.Length), _bytes));
    }

    // An array's numbers and strings as items; anything else in it is read past and dropped, as no text operator uses it.
    private ContentOperand Array(ReadOnlySpan<byte> content, PdfObjectParser parser, ref int position)
    {
        var first = _itemCount;
        while (true)
        {
            var lexer = new PdfLexer(content, position);
            var token = lexer.Next();
            switch (token.Kind)
            {
                case PdfTokenKind.EndOfInput:
                    return new ContentOperand(PdfTokenKind.ArrayOpen, 0, first, _itemCount - first, null);
                case PdfTokenKind.ArrayClose:
                    position = lexer.Position;
                    return new ContentOperand(PdfTokenKind.ArrayOpen, 0, first, _itemCount - first, null);
                case PdfTokenKind.Number:
                    AddItem(new ContentOperand(PdfTokenKind.Number, lexer.NumberValue(token), 0, 0, null));
                    position = lexer.Position;
                    break;
                case PdfTokenKind.LiteralString or PdfTokenKind.HexString:
                    AddItem(new ContentOperand(token.Kind, 0, token.Start, token.Length, null));
                    position = lexer.Position;
                    break;
                case PdfTokenKind.Name or PdfTokenKind.Keyword or PdfTokenKind.DictionaryClose or PdfTokenKind.BraceClose:
                    position = lexer.Position;
                    break;
                default:
                    parser.Parse(ref position); // a nested array or dictionary, read whole
                    break;
            }
        }
    }

    private void AddItem(in ContentOperand item)
    {
        if (_itemCount == _items.Length)
            System.Array.Resize(ref _items, _items.Length * 2);
        _items[_itemCount++] = item;
    }

    // A name without escapes is looked up by its bytes: the shared instance of a name every file repeats, or the one this
    // content met before, so a resource name shown on every line is made once.
    private PdfName Name(PdfToken token, ref PdfLexer lexer)
    {
        var raw = lexer.Data.Slice(token.Start + 1, token.Length - 1);
        if (raw.Length > 64 || raw.IndexOf((byte)'#') >= 0 || raw.IndexOfAnyExceptInRange((byte)0x21, (byte)0x7E) >= 0)
            return lexer.Name(token);
        if (PdfNames.Find(raw) is { } known)
            return known;
        Span<char> chars = stackalloc char[raw.Length];
        for (var i = 0; i < raw.Length; i++)
            chars[i] = (char)raw[i];
        var lookup = _names.GetAlternateLookup<ReadOnlySpan<char>>();
        if (lookup.TryGetValue(chars, out var seen))
            return seen;
        var name = lexer.Name(token);
        if (_names.Count < MaxNames)
            _names[name.Value] = name;
        return name;
    }
}
