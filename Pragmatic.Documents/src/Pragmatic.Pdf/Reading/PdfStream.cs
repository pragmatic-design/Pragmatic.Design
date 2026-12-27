using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Reading;

/// <summary>
///     A stream object as read from a file: its dictionary, and its data as the file holds it. The
///     data is decoded on demand through the standard filters and CCITT fax; another image filter (DCT,
///     JPX, JBIG2) is left in place and named, for the caller to hand to an image decoder.
/// </summary>
internal sealed class PdfStream : PdfDictionary
{
    private readonly PdfDocumentReader? _document;
    private ReadOnlyMemory<byte>? _decoded;
    private string? _imageFilter;

    internal PdfStream(PdfDictionary dictionary, ReadOnlyMemory<byte> raw, PdfDocumentReader? document)
    {
        foreach (var (key, value) in dictionary.Entries)
            Set(key, value);
        Raw = raw;
        _document = document;
    }

    private PdfStream(PdfDictionary adopted, ReadOnlyMemory<byte> raw, PdfDocumentReader? document, bool _)
        : base(adopted)
    {
        Raw = raw;
        _document = document;
    }

    /// <summary>A stream over a dictionary its caller drops: the entries are taken over, not copied.</summary>
    internal static PdfStream Adopting(PdfDictionary dictionary, ReadOnlyMemory<byte> raw, PdfDocumentReader? document) => new(dictionary, raw, document, true);

    /// <summary>The data as it is in the file: encoded by the filters, and decrypted when the file is.</summary>
    public ReadOnlyMemory<byte> Raw { get; internal set; }

    /// <summary>The filter left on the data by <see cref="Decode" />, when it is one for images; null when fully decoded.</summary>
    public string? ImageFilter
    {
        get
        {
            Decode();
            return _imageFilter;
        }
    }

    /// <summary>The data through every standard filter, in the order the dictionary lists them, up to an image filter if any.</summary>
    public ReadOnlyMemory<byte> Decode()
    {
        if (_decoded is { } decoded)
            return decoded;
        var result = PdfFilters.Decode(Raw, FilterNames(), DecodeParameters(), out _imageFilter, _document?.Budget);
        _decoded = result;
        return result;
    }

    private List<string> FilterNames()
    {
        var names = new List<string>(2);
        var filter = _document?.Resolve(this["Filter"]) ?? this["Filter"];
        switch (filter)
        {
            case PdfName name:
                names.Add(name.Value);
                break;
            case PdfArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if ((_document?.Resolve(array[i]) ?? array[i]) is PdfName item)
                        names.Add(item.Value);
                }

                break;
        }

        return names;
    }

    private List<PdfDictionary?> DecodeParameters()
    {
        var parameters = new List<PdfDictionary?>(2);
        var parms = _document?.Resolve(this["DecodeParms"] ?? this["DP"]) ?? this["DecodeParms"] ?? this["DP"];
        switch (parms)
        {
            case PdfDictionary dictionary:
                parameters.Add(Resolved(dictionary));
                break;
            case PdfArray array:
                for (var i = 0; i < array.Count; i++)
                    parameters.Add((_document?.Resolve(array[i]) ?? array[i]) is PdfDictionary item ? Resolved(item) : null);
                break;
        }

        return parameters;
    }

    /// <summary>The parameters with every value resolved, so the filters read plain numbers.</summary>
    private PdfDictionary Resolved(PdfDictionary dictionary)
    {
        if (_document is null)
            return dictionary;
        var copy = new PdfDictionary();
        foreach (var (key, value) in dictionary.Entries)
            copy.Set(key.Value, _document.Resolve(value) ?? PdfNull.Instance);
        return copy;
    }

    /// <summary>The integer a key holds, resolved, or the default.</summary>
    public int IntegerOf(string key, int fallback)
    {
        var value = _document?.Resolve(this[key]) ?? this[key];
        return value is PdfNumber number ? (int)number.Value : fallback;
    }
}
