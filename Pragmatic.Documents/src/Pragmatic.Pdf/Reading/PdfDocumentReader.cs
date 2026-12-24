using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Security;

namespace Pragmatic.Pdf.Reading;

/// <summary>
///     An existing PDF: its objects on demand, by number, through the cross-reference data or a
///     rebuilt table when that fails; the catalog, the information dictionary, the pages with their
///     inherited attributes. Encrypted files are decrypted with the standard security handler. The
///     whole file stays in memory; objects are parsed once and cached.
/// </summary>
internal sealed class PdfDocumentReader
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly PdfObjectParser _parser;
    private readonly CrossReference _xref;
    private readonly Dictionary<int, PdfObject> _cache = [];
    private readonly Dictionary<int, Dictionary<int, int>> _objectStreamOffsets = []; // stream number → object number → offset in the decoded data
    private readonly HashSet<int> _parsing = [];
    private List<PdfPage>? _pages;

    private PdfDocumentReader(ReadOnlyMemory<byte> data, string? password)
    {
        _data = data;
        _parser = new PdfObjectParser(data, this);
        _xref = CrossReference.Read(_parser);
        if (_xref.Trailer["Encrypt"] is { } encrypt)
        {
            EncryptReference = (encrypt as PdfIndirect)?.Reference;
            var dictionary = Resolve(encrypt) as PdfDictionary ?? throw new PdfReadException("The /Encrypt entry is not a dictionary.");
            var ids = Resolve(_xref.Trailer["ID"]) as PdfArray;
            var firstId = ids is { Count: > 0 } && Resolve(ids[0]) is PdfString id ? id.Bytes.ToArray() : [];
            Security = StandardSecurityHandler.Open(this, dictionary, firstId, password ?? "");
            _cache.Clear(); // what was parsed before the handler was ready was not decrypted
        }

        Catalog = Resolve(_xref.Trailer["Root"]) as PdfDictionary ?? throw new PdfReadException("The catalog is missing or not a dictionary.");
        if (Catalog["Pages"] is null)
            throw new PdfReadException("The catalog has no page tree.");
    }

    public static PdfDocumentReader Open(ReadOnlyMemory<byte> data, string? password = null)
    {
        if (data.Length < 8 || data.Span.IndexOf("%PDF"u8) is var header && (header < 0 || header > 1024))
            throw new PdfReadException("Not a PDF: no %PDF header in the first kilobyte.");
        return new PdfDocumentReader(data, password);
    }

    public ReadOnlyMemory<byte> Data => _data;

    public PdfDictionary Trailer => _xref.Trailer;

    public PdfDictionary Catalog { get; }

    public PdfDictionary? Info => Resolve(Trailer["Info"]) as PdfDictionary;

    /// <summary>The security handler when the file is encrypted; null otherwise.</summary>
    internal StandardSecurityHandler? Security { get; }

    public bool IsEncrypted => Security is not null;

    /// <summary>The /Encrypt dictionary's object, whose strings are the one thing in an encrypted file never encrypted.</summary>
    internal PdfReference? EncryptReference { get; }

    /// <summary>Whether the cross-reference data had to be rebuilt by scanning the file.</summary>
    public bool WasRepaired => _xref.Rebuilt;

    internal CrossReference CrossReference => _xref;

    /// <summary>The highest object number in use, for a writer appending to this file.</summary>
    public int HighestObjectNumber => Math.Max(_xref.HighestNumber, Trailer["Size"] is PdfNumber size ? (int)size.Value - 1 : 0);

    /// <summary>Follows references until a direct object; null for a missing object or a null value.</summary>
    public PdfObject? Resolve(PdfObject? value)
    {
        var hops = 0;
        while (value is PdfIndirect indirect)
        {
            value = GetObject(indirect.Reference);
            if (++hops > 64)
                throw new PdfReadException("A chain of references does not end.");
        }

        return value is PdfNull ? null : value;
    }

    /// <summary>The value a dictionary holds under a key, resolved; null when missing or not of the type asked.</summary>
    public T? Get<T>(PdfDictionary? dictionary, string key) where T : PdfObject => dictionary is null ? null : Resolve(dictionary[key]) as T;

    /// <summary>The object with a number, parsed from the file or an object stream; <see cref="PdfNull" /> when absent or unreadable.</summary>
    public PdfObject GetObject(PdfReference reference)
    {
        if (_cache.TryGetValue(reference.Number, out var cached))
            return cached;
        if (!_parsing.Add(reference.Number))
            return PdfNull.Instance; // a cycle (a stream whose /Length is itself)
        try
        {
            var value = Load(reference.Number);
            _cache[reference.Number] = value;
            return value;
        }
        finally
        {
            _parsing.Remove(reference.Number);
        }
    }

    private PdfObject Load(int number)
    {
        if (!_xref.TryGet(number, out var entry))
        {
            if (_xref.Rebuilt)
                return PdfNull.Instance;
            _xref.Rebuild(_parser);
            _cache.Clear();
            return _xref.TryGet(number, out entry) ? Load(number) : PdfNull.Instance;
        }

        switch (entry.Kind)
        {
            case XrefEntryKind.Offset:
                try
                {
                    var (reference, value) = _parser.ParseIndirect((int)entry.Offset, number);
                    return value;
                }
                catch (Exception e) when (e is PdfReadException or ArgumentOutOfRangeException)
                {
                    if (_xref.Rebuilt)
                        return PdfNull.Instance;
                    _xref.Rebuild(_parser);
                    _cache.Clear();
                    return Load(number);
                }

            case XrefEntryKind.InStream:
                return LoadFromObjectStream(entry.StreamNumber, number);
            default:
                return PdfNull.Instance;
        }
    }

    private PdfObject LoadFromObjectStream(int streamNumber, int number)
    {
        if (!_objectStreamOffsets.TryGetValue(streamNumber, out var offsets))
        {
            offsets = [];
            _objectStreamOffsets[streamNumber] = offsets;
            if (GetObject(new PdfReference(streamNumber)) is PdfStream stream)
            {
                var data = stream.Decode().Span;
                var first = stream.IntegerOf("First", 0);
                var count = stream.IntegerOf("N", 0);
                var lexer = new PdfLexer(data, 0);
                for (var i = 0; i < count; i++)
                {
                    var n = lexer.Next();
                    var o = lexer.Next();
                    if (n.Kind != PdfTokenKind.Number || o.Kind != PdfTokenKind.Number)
                        break;
                    offsets[(int)lexer.NumberValue(n)] = first + (int)lexer.NumberValue(o);
                }
            }
        }

        if (!offsets.TryGetValue(number, out var offset) || GetObject(new PdfReference(streamNumber)) is not PdfStream objectStream)
            return PdfNull.Instance;
        var decoded = objectStream.Decode();
        if (offset < 0 || offset >= decoded.Length)
            return PdfNull.Instance;
        // Objects in a stream are never encrypted on their own: parsed without an owner.
        var parser = new PdfObjectParser(decoded, this);
        var position = offset;
        return parser.Parse(ref position);
    }

    // Pages

    public int PageCount => Pages.Count;

    /// <summary>The pages in order, each with the attributes it inherits from the tree.</summary>
    public IReadOnlyList<PdfPage> Pages => _pages ??= CollectPages();

    private List<PdfPage> CollectPages()
    {
        var pages = new List<PdfPage>();
        var root = Catalog["Pages"] as PdfIndirect;
        var visited = new HashSet<int>();
        if (root is not null)
            Walk(root.Reference, new PdfDictionary(), pages, visited, 0);
        if (pages.Count == 0 && Resolve(Catalog["Pages"]) is PdfDictionary { } direct && Get<PdfName>(direct, "Type")?.Value == "Page")
            pages.Add(new PdfPage(default, direct, new PdfDictionary()));
        return pages;
    }

    private static readonly string[] Inheritable = ["Resources", "MediaBox", "CropBox", "Rotate"];

    private void Walk(PdfReference reference, PdfDictionary inherited, List<PdfPage> pages, HashSet<int> visited, int depth)
    {
        if (depth > 64 || !visited.Add(reference.Number))
            return;
        if (GetObject(reference) is not PdfDictionary node)
            return;
        var attributes = new PdfDictionary();
        foreach (var key in Inheritable)
        {
            if (node[key] is { } own)
                attributes.Set(key, own);
            else if (inherited[key] is { } up)
                attributes.Set(key, up);
        }

        var type = Get<PdfName>(node, "Type")?.Value;
        var kids = Get<PdfArray>(node, "Kids");
        if (type == "Pages" || (type is null && kids is not null))
        {
            if (kids is null)
                return;
            for (var i = 0; i < kids.Count; i++)
            {
                if (kids[i] is PdfIndirect kid)
                    Walk(kid.Reference, attributes, pages, visited, depth + 1);
            }
        }
        else
        {
            pages.Add(new PdfPage(reference, node, attributes));
        }
    }
}
