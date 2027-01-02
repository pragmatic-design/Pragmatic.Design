using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Archive;

/// <summary>
///     What a PDF/A conversion must know of a document before it writes anything: every font its pages, forms, patterns,
///     Type 3 glyphs and annotation appearances reach, and the device colour families they paint in (DeviceRGB and DeviceCMYK,
///     which PDF/A reads against the output intent), each with the first page it was found on.
/// </summary>
internal sealed class ArchiveScan
{
    private const int MaxDepth = 32;

    private readonly PdfDocumentReader _reader;
    private readonly HashSet<PdfObject> _visited = new(ReferenceEqualityComparer.Instance);
    private int _page;

    private ArchiveScan(PdfDocumentReader reader) => _reader = reader;

    /// <summary>Each font by the object that holds it, with the first page it was found on.</summary>
    public Dictionary<PdfReference, int> Fonts { get; } = [];

    /// <summary>Fonts written inline in a resource dictionary, which cannot be replaced there: with the page.</summary>
    public List<(PdfDictionary Font, int Page)> InlineFonts { get; } = [];

    /// <summary>The first page that paints in DeviceRGB not covered by a <c>DefaultRGB</c>, or 0.</summary>
    public int FirstRgbPage { get; private set; }

    /// <summary>The first page that paints in DeviceCMYK not covered by a <c>DefaultCMYK</c>, or 0.</summary>
    public int FirstCmykPage { get; private set; }

    /// <summary>The first page with a stream compressed with LZW, which PDF/A-2 forbids, or 0.</summary>
    public int FirstLzwPage { get; private set; }

    public static ArchiveScan Of(PdfDocumentReader reader)
    {
        var scan = new ArchiveScan(reader);
        for (var i = 0; i < reader.Pages.Count; i++)
        {
            scan._page = i + 1;
            var page = reader.Pages[i].Flattened();
            var resources = reader.Resolve(page["Resources"]) as PdfDictionary;
            foreach (var content in scan.Contents(page["Contents"]))
                scan.Content(content, resources, 0);
            scan.Resources(resources, 0);
            if (reader.Resolve(page["Annots"]) is PdfArray annotations)
            {
                for (var a = 0; a < annotations.Count; a++)
                {
                    if (reader.Resolve(annotations[a]) is PdfDictionary annotation && reader.Resolve(annotation["AP"]) is PdfDictionary appearances)
                        scan.Appearances(appearances);
                }
            }
        }

        return scan;
    }

    private IEnumerable<PdfStream> Contents(PdfObject? value)
    {
        switch (_reader.Resolve(value))
        {
            case PdfStream stream:
                yield return stream;
                break;
            case PdfArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (_reader.Resolve(array[i]) is PdfStream part)
                        yield return part;
                }

                break;
        }
    }

    private void Appearances(PdfDictionary appearances)
    {
        foreach (var (_, value) in appearances.Entries)
        {
            switch (_reader.Resolve(value))
            {
                case PdfStream form:
                    Form(form, 0);
                    break;
                case PdfDictionary states:
                    foreach (var (_, state) in states.Entries)
                    {
                        if (_reader.Resolve(state) is PdfStream stateForm)
                            Form(stateForm, 0);
                    }

                    break;
            }
        }
    }

    private void Form(PdfStream form, int depth)
    {
        if (depth > MaxDepth || !_visited.Add(form))
            return;
        var resources = _reader.Resolve(form["Resources"]) as PdfDictionary;
        Content(form, resources, depth);
        Resources(resources, depth);
    }

    private void Resources(PdfDictionary? resources, int depth)
    {
        if (resources is null || depth > MaxDepth || !_visited.Add(resources))
            return;
        var covered = _reader.Get<PdfDictionary>(resources, "ColorSpace");
        var rgbCovered = covered?["DefaultRGB"] is not null;
        var cmykCovered = covered?["DefaultCMYK"] is not null;

        if (covered is not null)
        {
            foreach (var (key, space) in covered.Entries)
            {
                if (key.Value is not ("DefaultRGB" or "DefaultCMYK" or "DefaultGray"))
                    Space(space, rgbCovered, cmykCovered, 0);
            }
        }

        if (_reader.Get<PdfDictionary>(resources, "Font") is { } fonts)
        {
            foreach (var (_, value) in fonts.Entries)
                Font(value, depth);
        }

        if (_reader.Get<PdfDictionary>(resources, "XObject") is { } xObjects)
        {
            foreach (var (_, value) in xObjects.Entries)
            {
                if (_reader.Resolve(value) is not PdfStream xObject)
                    continue;
                Filters(xObject);
                if (_reader.Get<PdfName>(xObject, "Subtype")?.Value == "Form")
                    Form(xObject, depth + 1);
                else
                    Space(xObject["ColorSpace"], rgbCovered, cmykCovered, 0);
            }
        }

        if (_reader.Get<PdfDictionary>(resources, "Shading") is { } shadings)
        {
            foreach (var (_, value) in shadings.Entries)
            {
                if (_reader.Resolve(value) is PdfDictionary shading)
                    Space(shading["ColorSpace"], rgbCovered, cmykCovered, 0);
            }
        }

        if (_reader.Get<PdfDictionary>(resources, "Pattern") is { } patterns)
        {
            foreach (var (_, value) in patterns.Entries)
            {
                switch (_reader.Resolve(value))
                {
                    case PdfStream tiling:
                        Form(tiling, depth + 1);
                        break;
                    case PdfDictionary shadingPattern when _reader.Get<PdfDictionary>(shadingPattern, "Shading") is { } shading:
                        Space(shading["ColorSpace"], rgbCovered, cmykCovered, 0);
                        break;
                }
            }
        }
    }

    private void Font(PdfObject value, int depth)
    {
        if (value is PdfIndirect indirect)
            Fonts.TryAdd(indirect.Reference, _page);
        else if (value is PdfDictionary inline)
            InlineFonts.Add((inline, _page));

        // A Type 3 font's glyphs are content streams with resources of their own.
        if (_reader.Resolve(value) is PdfDictionary font && _reader.Get<PdfName>(font, "Subtype")?.Value == "Type3" && _visited.Add(font))
        {
            var resources = _reader.Resolve(font["Resources"]) as PdfDictionary;
            if (_reader.Get<PdfDictionary>(font, "CharProcs") is { } glyphs)
            {
                foreach (var (_, glyph) in glyphs.Entries)
                {
                    if (_reader.Resolve(glyph) is PdfStream procedure)
                        Content(procedure, resources, depth + 1);
                }
            }

            Resources(resources, depth + 1);
        }
    }

    /// <summary>The device families a colour space is made of: its base, its alternate, or itself.</summary>
    private void Space(PdfObject? value, bool rgbCovered, bool cmykCovered, int depth)
    {
        if (depth > 4)
            return;
        switch (_reader.Resolve(value))
        {
            case PdfName name:
                Family(name.Value, rgbCovered, cmykCovered);
                break;
            case PdfArray { Count: > 0 } array when _reader.Resolve(array[0]) is PdfName family:
                var next = family.Value switch
                {
                    "Indexed" or "Pattern" when array.Count > 1 => array[1],
                    "Separation" when array.Count > 2 => array[2],
                    "DeviceN" when array.Count > 2 => array[2],
                    _ => null,
                };
                if (next is not null)
                    Space(next, rgbCovered, cmykCovered, depth + 1);
                break;
        }
    }

    private void Family(string name, bool rgbCovered, bool cmykCovered)
    {
        if (name is "DeviceRGB" or "RGB" && !rgbCovered && FirstRgbPage == 0)
            FirstRgbPage = _page;
        else if (name is "DeviceCMYK" or "CMYK" && !cmykCovered && FirstCmykPage == 0)
            FirstCmykPage = _page;
    }

    private void Filters(PdfStream stream)
    {
        var filter = _reader.Resolve(stream["Filter"]);
        var lzw = filter is PdfName { Value: "LZWDecode" or "LZW" }
                  || filter is PdfArray array && Enumerable.Range(0, array.Count).Any(i => _reader.Resolve(array[i]) is PdfName { Value: "LZWDecode" or "LZW" });
        if (lzw && FirstLzwPage == 0)
            FirstLzwPage = _page;
    }

    /// <summary>The device colour operators of a content stream, and the colour space names its inline images give.</summary>
    private void Content(PdfStream stream, PdfDictionary? resources, int depth)
    {
        if (depth > MaxDepth)
            return;
        Filters(stream);
        var spaces = _reader.Get<PdfDictionary>(resources, "ColorSpace");
        var rgbCovered = spaces?["DefaultRGB"] is not null;
        var cmykCovered = spaces?["DefaultCMYK"] is not null;
        var data = stream.Decode().Span;
        var position = 0;
        var inlineImage = false;
        string? lastName = null;
        while (true)
        {
            var lexer = new PdfLexer(data, position);
            var token = lexer.Next();
            if (token.Kind == PdfTokenKind.EndOfInput)
                break;
            position = lexer.Position;
            if (token.Kind == PdfTokenKind.Name)
            {
                lastName = lexer.NameValue(token);
                if (inlineImage)
                    Family(lastName, rgbCovered, cmykCovered);
                continue;
            }

            if (token.Kind != PdfTokenKind.Keyword)
                continue;
            var op = data.Slice(token.Start, token.Length);
            // A device space named by cs or CS directly, not through the resources.
            if ((op.SequenceEqual("cs"u8) || op.SequenceEqual("CS"u8)) && lastName is not null)
                Family(lastName, rgbCovered, cmykCovered);
            if (op.SequenceEqual("k"u8) || op.SequenceEqual("K"u8))
                Family("DeviceCMYK", rgbCovered, cmykCovered);
            else if (op.SequenceEqual("rg"u8) || op.SequenceEqual("RG"u8))
                Family("DeviceRGB", rgbCovered, cmykCovered);
            else if (op.SequenceEqual("BI"u8))
                inlineImage = true;
            else if (op.SequenceEqual("ID"u8))
            {
                inlineImage = false;
                position = EndOfInlineImage(data, position);
            }
        }
    }

    /// <summary>Past the <c>EI</c> that ends an inline image's data: whitespace before it, whitespace or a delimiter after.</summary>
    private static int EndOfInlineImage(ReadOnlySpan<byte> data, int from)
    {
        for (var at = from + 1; at + 1 < data.Length; at++)
        {
            if (data[at] == (byte)'E' && data[at + 1] == (byte)'I' && PdfLexer.IsWhitespace(data[at - 1])
                && (at + 2 >= data.Length || PdfLexer.IsWhitespace(data[at + 2]) || PdfLexer.IsDelimiter(data[at + 2])))
                return at + 2;
        }

        return data.Length;
    }
}
