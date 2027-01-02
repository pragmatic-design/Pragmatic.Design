using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Security;

namespace Pragmatic.Pdf.Reading;

/// <summary>
///     An existing PDF: its objects on demand, by number, through the cross-reference data or a
///     rebuilt table when that fails; the catalog, the information dictionary, the pages with their
///     inherited attributes. Encrypted files are decrypted with the standard security handler or the
///     public-key one. The whole file stays in memory; objects are parsed once and cached.
/// </summary>
internal sealed class PdfDocumentReader
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly PdfCredentials _credentials;
    private readonly PdfObjectParser _parser;
    private readonly CrossReference _xref;
    private readonly Dictionary<int, PdfObject> _cache = [];
    private readonly Dictionary<int, Dictionary<int, int>> _objectStreamOffsets = []; // stream number → object number → offset in the decoded data
    private readonly HashSet<int> _parsing = [];
    private List<PdfPage>? _pages;

    private PdfDocumentReader(ReadOnlyMemory<byte> data, PdfCredentials credentials, PdfReadBudget budget)
    {
        _data = data;
        _credentials = credentials;
        Budget = budget;
        _parser = new PdfObjectParser(data, this);
        _xref = CrossReference.Read(_parser);
        if (_xref.Trailer["Encrypt"] is { } encrypt)
        {
            EncryptReference = (encrypt as PdfIndirect)?.Reference;
            var dictionary = Resolve(encrypt) as PdfDictionary ?? throw new PdfReadException("The /Encrypt entry is not a dictionary.");
            Security = Get<PdfName>(dictionary, "Filter")?.Value switch
            {
                "Standard" => StandardSecurityHandler.Open(this, dictionary, FirstId(), credentials.Password ?? ""),
                "Adobe.PubSec" => PublicKeySecurityHandler.Open(this, dictionary, credentials.Certificate),
                var filter => throw new PdfReadException(PdfOpenFailure.UnsupportedSecurity, $"Encrypted with the /{filter} security handler, a plug-in this library does not have: only /Standard and /Adobe.PubSec are read."),
            };
            _cache.Clear(); // what was parsed before the handler was ready was not decrypted
        }

        Catalog = Resolve(_xref.Trailer["Root"]) as PdfDictionary ?? throw new PdfReadException("The catalog is missing or not a dictionary.");
        if (Catalog["Pages"] is null)
            throw new PdfReadException("The catalog has no page tree.");
    }

    /// <summary>Opens a file within <paramref name="budget" />; without one, within <see cref="PdfReadLimits.Default" /> and no clock.</summary>
    public static PdfDocumentReader Open(ReadOnlyMemory<byte> data, PdfCredentials? credentials = null, PdfReadBudget? budget = null)
    {
        budget ??= new PdfReadBudget(PdfReadLimits.Default);
        if (data.Length > budget.Limits.MaxFileSize)
            throw new PdfLimitException(PdfReadLimit.FileSize, $"A file of {data.Length} bytes, larger than {budget.Limits.MaxFileSize}.");
        if (data.Length < 8 || data.Span.IndexOf("%PDF"u8) is var header && (header < 0 || header > 1024))
            throw new PdfReadException(PdfOpenFailure.NotAPdf, "Not a PDF: no %PDF header in the first kilobyte.");
        return new PdfDocumentReader(data, credentials ?? new PdfCredentials(), budget);
    }

    /// <summary>Opens a file with a password, within <paramref name="budget" />.</summary>
    public static PdfDocumentReader Open(ReadOnlyMemory<byte> data, string? password, PdfReadBudget? budget = null)
        => Open(data, new PdfCredentials(password), budget);

    /// <summary>
    ///     The file as its first <paramref name="length" /> bytes left it: an earlier revision, which ends where an incremental
    ///     update begins. Opened with this file's credentials, within its budget, so the operation's clock still runs.
    /// </summary>
    internal PdfDocumentReader Revision(int length) => Open(_data[..length], _credentials, Budget);

    /// <summary>The credentials the file was opened with, for a reader of the same file after an edit.</summary>
    internal PdfCredentials Credentials => _credentials;

    private byte[] FirstId()
    {
        var ids = Resolve(_xref.Trailer["ID"]) as PdfArray;
        return ids is { Count: > 0 } && Resolve(ids[0]) is PdfString id ? id.Bytes.ToArray() : [];
    }

    /// <summary>The limits this file is read within, checked by the parser, the filters and the page walk.</summary>
    internal PdfReadBudget Budget { get; }

    public ReadOnlyMemory<byte> Data => _data;

    public PdfDictionary Trailer => _xref.Trailer;

    public PdfDictionary Catalog { get; }

    public PdfDictionary? Info => Resolve(Trailer["Info"]) as PdfDictionary;

    /// <summary>The security handler when the file is encrypted; null otherwise.</summary>
    internal PdfCryptor? Security { get; }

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
        Budget.CheckTime();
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
                    // An offset past int's range is past any file read here; -1 sends it to the same refusal.
                    var (reference, value) = _parser.ParseIndirect(entry.Offset <= int.MaxValue ? (int)entry.Offset : -1, number);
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
        if (!TryObjectStreamPosition(streamNumber, number, out var decoded, out var offset))
            return PdfNull.Instance;
        // Objects in a stream are never encrypted on their own: parsed without an owner.
        var parser = new PdfObjectParser(decoded, this);
        var position = offset;
        return parser.Parse(ref position);
    }

    /// <summary>Where an object of an object stream starts in the stream's decoded data.</summary>
    private bool TryObjectStreamPosition(int streamNumber, int number, out ReadOnlyMemory<byte> decoded, out int offset)
    {
        decoded = default;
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

        if (!offsets.TryGetValue(number, out offset) || GetObject(new PdfReference(streamNumber)) is not PdfStream objectStream)
            return false;
        decoded = objectStream.Decode();
        return offset >= 0 && offset < decoded.Length;
    }

    /// <summary>
    ///     The bytes an object's value starts in, and where, for a copier that writes it as it is instead of parsing
    ///     it: the file after <c>n g obj</c>, or an object stream's decoded data. False when the bytes are not the
    ///     value as written out (an encrypted file, whose strings must be decrypted) or the entry does not lead to the
    ///     object; the caller then goes through <see cref="GetObject" />, which repairs what it can.
    /// </summary>
    internal bool TryLocate(int number, out ReadOnlyMemory<byte> data, out int position)
    {
        data = default;
        position = 0;
        if (Security is not null || !_xref.TryGet(number, out var entry))
            return false;
        switch (entry.Kind)
        {
            case XrefEntryKind.Offset when entry.Offset >= 0 && entry.Offset < _data.Length:
                var lexer = new PdfLexer(_data.Span, (int)entry.Offset);
                var n = lexer.Next();
                var generation = lexer.Next();
                var keyword = lexer.Next();
                if (n.Kind != PdfTokenKind.Number || generation.Kind != PdfTokenKind.Number || !lexer.KeywordIs(keyword, "obj"u8) || (int)lexer.NumberValue(n) != number)
                    return false;
                data = _data;
                position = lexer.Position;
                return true;
            case XrefEntryKind.InStream:
                return TryObjectStreamPosition(entry.StreamNumber, number, out data, out position);
            default:
                return false;
        }
    }

    /// <summary>
    ///     The text decoders of the fonts read so far, by font dictionary, kept with the objects they were made from: a font
    ///     its ToUnicode CMap, widths and program parsed once for the document, not once a page.
    /// </summary>
    public Dictionary<PdfDictionary, Extraction.FontDecoder> TextFonts { get; } = new(ReferenceEqualityComparer.Instance);

    // Pages

    public int PageCount => Pages.Count;

    /// <summary>The pages in order, each with the attributes it inherits from the tree.</summary>
    public IReadOnlyList<PdfPage> Pages => _pages ??= CollectPagesOrRebuild();

    // A page tree that gives no page is damage in the cross-reference data, which can point each object somewhere that parses
    // (an entry marked free, an xref stream decoded out of step): the objects themselves are found by scanning the file.
    private List<PdfPage> CollectPagesOrRebuild()
    {
        var pages = CollectPages();
        if (pages.Count > 0 || _xref.Rebuilt)
            return pages;
        _xref.Rebuild(_parser);
        _cache.Clear();
        return CollectPages();
    }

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
        Budget.CheckTime();
        if (GetObject(reference) is not PdfDictionary node)
            return;
        var attributes = new PdfDictionary(Inheritable.Length);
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
            Budget.CheckPageCount(pages.Count + 1);
            pages.Add(new PdfPage(reference, node, attributes));
        }
    }
}
