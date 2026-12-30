using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Documents.Pdf.Tests.Tagging;

/// <summary>A rendered file's structure tree, read back through <see cref="PdfDocumentReader" />: its elements, and their kids.</summary>
internal sealed class StructureTreeView
{
    private StructureTreeView(PdfDocumentReader reader, PdfDictionary root, PdfDictionary document)
    {
        Reader = reader;
        Root = root;
        Document = document;
    }

    public PdfDocumentReader Reader { get; }

    public PdfDictionary Root { get; }

    public PdfDictionary Document { get; }

    public static StructureTreeView Open(byte[] pdf)
    {
        var reader = PdfDocumentReader.Open(pdf);
        var root = Assert.IsType<PdfDictionary>(reader.Resolve(reader.Catalog["StructTreeRoot"]));
        var document = Assert.IsType<PdfDictionary>(reader.Resolve(root["K"]));
        return new StructureTreeView(reader, root, document);
    }

    public string? Type(PdfDictionary element) => Reader.Get<PdfName>(element, "S")?.Value;

    /// <summary>Everything an element's /K lists, resolved: elements, MCIDs, marked-content and object references.</summary>
    public List<PdfObject> Kids(PdfDictionary element) => Reader.Resolve(element["K"]) switch
    {
        PdfArray array => Enumerable.Range(0, array.Count).Select(i => Reader.Resolve(array[i])!).ToList(),
        { } single => [single],
        null => [],
    };

    /// <summary>The structure elements among an element's kids.</summary>
    public List<PdfDictionary> Children(PdfDictionary element) => Kids(element).OfType<PdfDictionary>().Where(kid => kid["S"] is not null).ToList();

    /// <summary>Every element under the document, the document included, with its parent's type, in document order.</summary>
    public List<(PdfDictionary Element, string? ParentType)> All()
    {
        var all = new List<(PdfDictionary, string?)>();
        Walk(Document, null);
        return all;

        void Walk(PdfDictionary element, string? parent)
        {
            all.Add((element, parent));
            foreach (var child in Children(element))
                Walk(child, Type(element));
        }
    }

    public List<PdfDictionary> OfType(string type) => All().Where(e => Type(e.Element) == type).Select(e => e.Element).ToList();

    /// <summary>An attribute of the Table owner (/A /O /Table), or null.</summary>
    public PdfObject? TableAttribute(PdfDictionary element, string key)
        => Reader.Resolve(element["A"]) is PdfDictionary attributes && Reader.Get<PdfName>(attributes, "O")?.Value == "Table" ? Reader.Resolve(attributes[key]) : null;
}
