using System.Globalization;
using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf.Layout.Tagging;
using Pragmatic.Pdf;
using Pragmatic.Pdf.Archive;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;
using Pragmatic.Imaging.Codecs.Fonts;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     Lays a <see cref="DocumentModel" /> out page by page and writes each page as it closes. What it
///     holds grows with the current page and the fonts' glyph sets, not with the document: a table's
///     rows are laid out one at a time, and the header and footer of every page are painted at the end,
///     when the page count is known, into streams the pages already reference.
/// </summary>
/// <remarks>
///     One class in files by responsibility: the pages and the flow here; the blocks
///     (<c>DocumentLayout.Blocks.cs</c>); inline content and footnotes (<c>.Inline.cs</c>); headings,
///     outline and contents (<c>.Navigation.cs</c>); what is painted at the end (<c>.Late.cs</c>).
/// </remarks>
internal sealed partial class DocumentLayout : IDisposable
{
    private readonly PdfDocumentWriter _document;
    private readonly DocumentFonts _fonts;
    private readonly DocumentImages _images;
    private readonly TextShaper _shaper;
    private readonly LayoutPool _pool = new();
    private readonly ManagedPdfRenderOptions _options;
    private readonly string _fileName;
    private PageComposer? _page;
    private int _pageCount;
    private DocumentPage _section = new();
    private bool _firstPageOfSection;
    private double? _spacingBelowPrevious;

    public DocumentLayout(Stream output, ManagedPdfRenderOptions options, string? title, IReadOnlyDictionary<string, byte[]>? resources)
    {
        _options = options;
        // Objects in compressed object streams, unless nothing is to be compressed: then the file stays one to read as text.
        _document = new PdfDocumentWriter(output, options.Compression == PdfCompression.None ? null : options.Compression);
        if (options.Encryption is { } encryption)
        {
            encryption.Check();
            _document.File.UseStandardEncryption(encryption);
        }

        _fonts = new DocumentFonts(options.Fonts ?? MachineFonts.WithPackaged, _document.File, options.PreferPackagedFonts);
        _images = new DocumentImages(_document.File, resources, options);
        _shaper = new TextShaper(_fonts);
        _fileName = title ?? "Document";
        _tree = new StructureTree(_document.File);
    }

    private readonly StructureTree _tree;

    public void Render(DocumentModel model)
    {
        _title = model.Title;
        _author = model.Author;
        _documentWatermark = model.Watermark;
        CheckWatermarks(model);

        // The headings, in order, before anything is laid out: a table of contents lists them before they
        // are reached, and a heading's page is a late field like a page number.
        foreach (var section in model.Pages)
            CollectHeadings(section.Content);

        foreach (var section in model.Pages)
        {
            // The open page belongs to the section before: it closes with that section's header, footer and watermark.
            ClosePage();
            _section = section;
            StartPage(model, section, firstOfSection: true);
            Blocks(section.Content, TextStyle.Default);
        }

        if (_page is null)
            StartPage(model, new DocumentPage(), firstOfSection: true);
        ClosePage();
        FinishLatePages();
        _fonts.Finish(_images, GraphicsStates());
        FinishNavigation();
        if (_labelRanges.Count > 0)
            _document.Catalog.Set("PageLabels", PageLabels());
        // Tagged (§14.8): the structure tree, and the statement that the file follows the tagged PDF conventions.
        _document.Catalog.Set("StructTreeRoot", _tree.Finish());
        _document.Catalog.Set("MarkInfo", new PdfDictionary().Set("Marked", PdfBoolean.True));
        _document.Finish(Information(model));
    }

    private const string Producer = "Pragmatic.Pdf (managed)";

    /// <summary>The information dictionary, with the model's custom entries; the same metadata as XMP, and the language, into the catalog.</summary>
    private PdfDictionary Information(DocumentModel model)
    {
        var info = new PdfDictionary().SetText("Producer", Producer);
        if (model.Title is { } title)
        {
            info.SetText("Title", title);
            // A viewer shows the title, not the file name, as PDF/UA asks of every file with one.
            _document.Catalog.Set("ViewerPreferences", new PdfDictionary().Set("DisplayDocTitle", PdfBoolean.True));
        }
        if (model.Author is { } author)
            info.SetText("Author", author);
        if (model.Subject is { } subject)
            info.SetText("Subject", subject);
        if (model.Keywords is { } keywords)
            info.SetText("Keywords", keywords);
        if (model.CreatedDate is { } created)
            info.Set("CreationDate", new PdfString(System.Text.Encoding.ASCII.GetBytes(created.ToString("'D:'yyyyMMddHHmmss", CultureInfo.InvariantCulture) + Offset(created))));
        if (model.Metadata is { } custom)
        {
            foreach (var (key, value) in custom)
            {
                if (key.Length > 0 && value is not null)
                    info.SetText(key, value);
            }
        }

        if (model.Language is { } language && language.Length > 0)
            _document.Catalog.SetText("Lang", language);
        var part = ConformanceLevel.PdfAPart(_options.Conformance);
        _document.Catalog.Set("Metadata", XmpMetadata.Write(_document.File, model.Title, model.Author, model.Subject, model.Keywords, model.CreatedDate, Producer,
            part, ConformanceLevel.PdfALevel(_options.Conformance) ?? "B", ConformanceLevel.IsPdfUA(_options.Conformance) ? 1 : 0));
        if (_options.Attachments.Count > 0)
            EmbedAttachments();
        if (part > 0)
        {
            // The output intent every device colour in the file is read against: sRGB, from the profile built in.
            var profile = _document.File.WriteStream(new PdfDictionary().Set("N", 3), SrgbProfile.Bytes);
            var intent = _document.File.Write(new PdfDictionary()
                .Set("Type", "OutputIntent")
                .Set("S", "GTS_PDFA1")
                .SetText("OutputConditionIdentifier", SrgbProfile.Description)
                .SetText("Info", SrgbProfile.Description)
                .SetText("RegistryName", "http://www.color.org")
                .Set("DestOutputProfile", profile));
            _document.Catalog.Set("OutputIntents", new PdfArray().Add(intent));
        }

        return info;

        static string Offset(DateTimeOffset date)
        {
            var offset = date.Offset;
            if (offset == TimeSpan.Zero)
                return "Z";
            return string.Create(CultureInfo.InvariantCulture, $"{(offset < TimeSpan.Zero ? '-' : '+')}{Math.Abs(offset.Hours):00}'{Math.Abs(offset.Minutes):00}'");
        }
    }

    /// <summary>The attachments: in the catalog's embedded files tree, in name order, and associated with the document.</summary>
    private void EmbedAttachments()
    {
        var modified = _options.Now ?? DateTimeOffset.UtcNow;
        var entries = new Dictionary<string, (byte[] Key, PdfObject Value)>(StringComparer.Ordinal);
        var associated = new PdfArray(_options.Attachments.Count);
        foreach (var attachment in _options.Attachments)
        {
            var specification = EmbeddedFiles.WriteSpecification(_document.File, attachment, attachment.Modified ?? modified, _options.Compression);
            var key = EmbeddedFiles.Key(attachment.FileName);
            // A name given twice is listed once, the later file under it; both stay associated.
            entries[Convert.ToHexString(key)] =(key, new PdfIndirect(specification));
            associated.Add(specification);
        }

        _document.Catalog.Set("Names", new PdfDictionary().Set("EmbeddedFiles", _document.File.Write(EmbeddedFiles.NameTree(entries.Values))));
        _document.Catalog.Set("AF", associated);
    }

    // Pages

    private void StartPage(DocumentModel model, DocumentPage section, bool firstOfSection)
    {
        ClosePage();
        var geometry = PageGeometry.From(section.PageSize ?? model.PageSize, section.Orientation ?? model.Orientation, section.Margins ?? model.Margins);
        _pageCount++;
        _page = new PageComposer(geometry, _pageCount, _document.File.Allocate(), _tree);
        _firstPageOfSection = firstOfSection;
        if (firstOfSection)
            BeginSection(section, _pageCount);
        DrawWatermarkBehind();
    }

    /// <summary>
    ///     Closes the page and opens the next with the same geometry. Headings waiting to be placed go on
    ///     the page that closes, unless the break is for the block they stick to: then they move with it.
    /// </summary>
    private void NewPage(bool keepPendingHeadings = false)
    {
        var geometry = _page!.Geometry;
        ClosePage(placePendingHeadings: !keepPendingHeadings);
        _pageCount++;
        _page = new PageComposer(geometry, _pageCount, _document.File.Allocate(), _tree);
        _firstPageOfSection = false;
        DrawWatermarkBehind();
    }

    /// <summary>Where the flow is now, as a destination: the current page and the height above its bottom edge.</summary>
    private (PdfReference Page, double Top) Here => (_page!.Reference, _page.Geometry.Height - _page.Y);

    private void ClosePage(bool placePendingHeadings = true)
    {
        if (_page is null)
            return;

        // Headings left at the end of a section or before an explicit break stay on this page; when they
        // do not fit, EnsureRoom closes this page without them and places them on the next, which is then
        // the page closed below.
        if (placePendingHeadings && _pendingHeadings.Count > 0)
            EnsureRoom(0);

        DrawFootnotes();
        var late = _document.File.Allocate();
        var useFirst = _firstPageOfSection && _section.DifferentFirstPage;
        _latePages.Add(new LatePage(late, _page.Reference, _page.Geometry,
            useFirst ? _section.FirstPageHeader : _section.Header,
            useFirst ? _section.FirstPageFooter : _section.Footer,
            _page.LateFields,
            WatermarkOf(_section) is { Layer: WatermarkLayer.OverContent } over ? over : null));
        _page.Close(_document, _fonts.Resources, late, _options.Compression);
        _page.Dispose();
        _page = null;
    }

    // Blocks

    private void Block(DocumentNode node, TextStyle inherited)
    {
        switch (node)
        {
            case TextNode text:
                Paragraph([text], inherited, text.Style, text.Style?.TextAlign ?? TextAlign.Left);
                break;
            case ParagraphNode paragraph:
                Paragraph(paragraph.Children, inherited, paragraph.Style, paragraph.Style?.TextAlign ?? TextAlign.Left);
                break;
            case HeadingNode heading:
                Heading(heading, inherited);
                break;
            case HyperlinkNode link:
                Paragraph([link], inherited, null, link.Style?.TextAlign ?? TextAlign.Left);
                break;
            case BookmarkNode bookmark:
                _destinations[bookmark.Name] = Here;
                Blocks(bookmark.Children, inherited);
                break;
            case ContainerNode container:
                Blocks(container.Children, inherited.Apply(container.Style));
                break;
            case TableNode table:
                _tree.Open("Table");
                new TableLayout(this, _shaper, _options).Render(table, inherited);
                _tree.Close();
                break;
            case ListNode list:
                List(list, inherited, 0);
                break;
            case SpacerNode spacer:
                _spacingBelowPrevious = null;
                _marginBelowPrevious = 0;
                Advance(Units.Pt(spacer.Height));
                break;
            case HorizontalRuleNode rule:
                Rule(rule);
                break;
            case PageBreakNode:
                NewPage();
                break;
            case FieldNode field:
                Paragraph([field], inherited, null, TextAlign.Left);
                break;
            case ImageNode image:
                Image(image, inherited);
                break;
            case TocNode toc:
                TableOfContents(toc, inherited);
                break;
            case BarcodeNode barcode:
                Barcode(barcode, inherited);
                break;
            case FootnoteNode footnote:
                // A footnote as a block is a paragraph of its mark alone, as today's engine renders it.
                Paragraph([footnote], inherited, null, TextAlign.Left);
                break;
            default:
                throw new PdfRenderException($"Unknown node type {node.GetType().Name}.");
        }
    }

    // Flow helpers

    /// <summary>The bottom margin of the block before, to collapse with the next block's top margin or default spacing.</summary>
    private double _marginBelowPrevious;

    /// <summary>
    ///     The space before a block: what the previous block asked for below itself when it did (a
    ///     heading); otherwise the larger of the previous block's bottom margin and this block's top
    ///     margin, or its default spacing when it sets none; none at the top of a page. With headings
    ///     waiting to be placed, the gap is kept and taken below them when they are.
    /// </summary>
    internal void BeforeBlock(double above, in BlockBox box = default)
    {
        var gap = _spacingBelowPrevious ?? Math.Max(_marginBelowPrevious, box.MarginTop ?? above);
        _spacingBelowPrevious = null;
        _marginBelowPrevious = 0;
        if (_pendingHeadings.Count > 0)
        {
            _pendingGapBelow = gap;
            return;
        }

        if (_page!.Y > _page.Geometry.Top)
            Advance(gap);
    }

    /// <summary>After a block: its bottom margin waits for the next block's top one.</summary>
    internal void AfterBlock(in BlockBox box) => _marginBelowPrevious = box.MarginBottom ?? 0;

    internal void Advance(double points)
    {
        if (_pendingHeadings.Count > 0)
        {
            EnsureRoom(points);
            _page!.Y += points;
            return;
        }

        if (_page!.Remaining < points)
            NewPage();
        else
            _page.Y += points;
    }

    /// <summary>
    ///     Starts a new page when less than <paramref name="points" /> remain, unless the page is still
    ///     empty; the headings waiting to be placed count with the block, so they move with it, and are
    ///     placed before it.
    /// </summary>
    internal void EnsureRoom(double points)
    {
        if (_page!.Remaining < PendingHeadingsHeight() + points && _page.Y > _page.Geometry.Top)
            NewPage(keepPendingHeadings: true);
        PlacePendingHeadings();
    }

    internal void BreakPage() => NewPage();

    internal PageComposer Page => _page!;

    internal LayoutPool Pool => _pool;

    internal StructureTree Tree => _tree;

    public void Dispose()
    {
        _page?.Dispose();
        _document.Dispose();
    }
}
