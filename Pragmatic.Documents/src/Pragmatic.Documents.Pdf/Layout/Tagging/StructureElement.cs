using System.Buffers;
using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Documents.Pdf.Layout.Tagging;

/// <summary>
///     One element of the structure tree (ISO 32000-1 §14.7.2): its standard type, and the content it owns in order, the
///     elements under it and the marked-content sequences on the pages. It joins the tree only when it first gets content,
///     so an element that ends empty is never written, and is written once it closes, when its content is complete.
/// </summary>
/// <remarks>
///     A tagged table has an element per cell, so the tree reuses an element once it is written: <see cref="Reset" /> makes
///     it a new one, with a new <see cref="Id" />. Its content is kept as object numbers, never as the elements, so nothing
///     refers to an element after it is written.
/// </remarks>
internal sealed class StructureElement
{
    // An element under this one (its object number, Page 0), or a marked-content sequence (its page's object number and MCID).
    // From the shared pool: a table's element has a child per row, and a list growing to that size on every file allocated
    // more than the rest of the tree.
    private (int Element, int Page, int Mcid)[] _kids = [];
    private int _kidCount;
    private string? _alt;
    private string? _structureId;
    private TableAttributes _table;

    // The page of its first marked-content sequence: its /Pg, against which a sequence on the same page is a bare MCID.
    private int _page;

    public StructureElement(string type, StructureElement? parent, string? alt, int id) => Reset(type, parent, alt, id);

    public string Type { get; private set; } = "";

    public StructureElement? Parent { get; private set; }

    /// <summary>Which element this is: distinct for every element of the tree, a reused object included.</summary>
    public int Id { get; private set; }

    /// <summary>The object it is written as; null until it joins the tree.</summary>
    public PdfReference? Reference { get; private set; }

    public bool Attached => Reference is not null;

    /// <summary>Makes this object a new, empty element.</summary>
    public void Reset(string type, StructureElement? parent, string? alt, int id)
    {
        Type = type;
        Parent = parent;
        Id = id;
        Reference = null;
        _alt = alt;
        _structureId = null;
        _table = default;
        _page = 0;
        _kidCount = 0;
    }

    /// <summary>The element's /ID, unique in the file: PDF/UA asks one of every Note.</summary>
    public void SetStructureId(string id) => _structureId = id;

    /// <summary>A table cell's attributes (§14.8.5.7): a header's scope, and the rows and columns it spans.</summary>
    public void SetTableAttributes(TableAttributes table) => _table = table;

    /// <summary>Lists <paramref name="annotation" /> on <paramref name="page" /> as the next piece of this element's content, by an object reference.</summary>
    public void OwnAnnotation(PdfReference annotation, PdfReference page)
    {
        if (_page == 0)
            _page = page.Number;
        AddKid((annotation.Number, page.Number, AnnotationKid));
    }

    // A kid whose MCID is this is an annotation, listed by an object reference: its object number, and its page.
    private const int AnnotationKid = -1;

    /// <summary>Joins the tree, its ancestors first, each listed in its parent's content where it starts.</summary>
    public void Attach(PdfFileWriter file)
    {
        if (Attached)
            return;
        Parent?.Attach(file);
        Reference = file.Allocate();
        Parent?.AddKid((Reference.Value.Number, 0, 0));
    }

    /// <summary>Records a marked-content sequence on <paramref name="page" /> as the next piece of this element's content.</summary>
    public void Own(PdfReference page, int mcid)
    {
        if (_page == 0)
            _page = page.Number;
        AddKid((0, page.Number, mcid));
    }

    /// <summary>Gives the array of its content back to the pool, once the tree is written and the element is not used again.</summary>
    public void Release()
    {
        var kids = _kids;
        _kids = [];
        _kidCount = 0;
        if (kids.Length > 0)
            ArrayPool<(int Element, int Page, int Mcid)>.Shared.Return(kids);
    }

    private void AddKid((int Element, int Page, int Mcid) kid)
    {
        if (_kidCount == _kids.Length)
        {
            var larger = ArrayPool<(int Element, int Page, int Mcid)>.Shared.Rent(Math.Max(8, _kids.Length * 2));
            _kids.AsSpan(0, _kidCount).CopyTo(larger);
            if (_kids.Length > 0)
                ArrayPool<(int Element, int Page, int Mcid)>.Shared.Return(_kids);
            _kids = larger;
        }

        _kids[_kidCount++] = kid;
    }

    /// <summary>Writes the element, which must have joined the tree, with the object of its parent, or of the tree's root for the topmost.</summary>
    public void Write(PdfFileWriter file, PdfReference parent)
    {
        var output = file.BeginDirectObject(Reference!.Value);
        output.Write("<</Type /StructElem /S /"u8);
        Ascii(output, Type);
        output.Write(" /P "u8);
        WriteReference(output, parent.Number);
        if (_page != 0)
        {
            output.Write(" /Pg "u8);
            WriteReference(output, _page);
        }

        output.Write(" /K "u8);
        if (_kidCount == 1)
        {
            WriteKid(output, _kids[0]);
        }
        else
        {
            output.Write("["u8);
            for (var i = 0; i < _kidCount; i++)
            {
                if (i > 0)
                    output.Write(" "u8);
                WriteKid(output, _kids[i]);
            }

            output.Write("]"u8);
        }

        if (_alt is not null)
        {
            output.Write(" /Alt "u8);
            file.WriteDirectValue(PdfString.FromText(_alt));
        }

        if (_structureId is not null)
        {
            output.Write(" /ID "u8);
            file.WriteDirectValue(PdfString.FromText(_structureId));
        }

        _table.Write(output);
        output.Write(">>"u8);
        file.EndDirectObject();
    }

    // An element by reference; a sequence on the element's page by its MCID alone, on another page as a marked-content reference;
    // an annotation as an object reference.
    private void WriteKid(IBufferWriter<byte> output, (int Element, int Page, int Mcid) kid)
    {
        if (kid.Mcid == AnnotationKid)
        {
            output.Write("<</Type /OBJR /Pg "u8);
            WriteReference(output, kid.Page);
            output.Write(" /Obj "u8);
            WriteReference(output, kid.Element);
            output.Write(">>"u8);
        }
        else if (kid.Element != 0)
        {
            WriteReference(output, kid.Element);
        }
        else if (kid.Page == _page)
        {
            PdfNumber.WriteNumber(output, kid.Mcid);
        }
        else
        {
            output.Write("<</Type /MCR /Pg "u8);
            WriteReference(output, kid.Page);
            output.Write(" /MCID "u8);
            PdfNumber.WriteNumber(output, kid.Mcid);
            output.Write(">>"u8);
        }
    }

    internal static void WriteReference(IBufferWriter<byte> output, int number)
    {
        PdfNumber.WriteNumber(output, number);
        output.Write(" 0 R"u8);
    }

    // A standard structure type: a name of plain ASCII letters and digits, written as it is.
    private static void Ascii(IBufferWriter<byte> output, string text)
    {
        var span = output.GetSpan(text.Length);
        output.Advance(Encoding.ASCII.GetBytes(text, span));
    }
}
