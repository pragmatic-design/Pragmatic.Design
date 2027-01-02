---
title: "PDF Rendering"
description: "The `Pragmatic.Documents.Pdf` package renders a `DocumentModel` to a PDF byte stream. The renderer is"
editUrl: https://github.com/pragmatic-design/Pragmatic.Design/edit/main/Pragmatic.Documents/docs/pdf-rendering.md
sidebar:
  order: 8
---
The `Pragmatic.Documents.Pdf` package renders a `DocumentModel` to a PDF byte stream. The renderer is
managed .NET: it lays the document out, embeds subsets of the fonts it uses and writes the file through
`Pragmatic.Pdf`, with no native library. Merge, split and page count (`PdfOperations`) are managed too.

---

## API surface

```csharp
public static class PdfRenderer
{
    public static bool IsSupported { get; }
    public static byte[] Render(DocumentModel model, PdfResources? resources = null, PdfRenderOptions? options = null);
    public static void RenderTo(Stream output, DocumentModel model, PdfResources? resources = null, PdfRenderOptions? options = null);
}

public static class PdfOperations
{
    public static byte[] Merge(params ReadOnlySpan<byte[]> pdfs);
    public static byte[] Split(ReadOnlyMemory<byte> pdf, uint fromPage, uint toPage);
    public static uint GetPageCount(ReadOnlyMemory<byte> pdf);
}
```

- `Render` returns the whole PDF as one `byte[]`.
- `RenderTo(Stream, ...)` renders the same `byte[]` and writes it to the stream. It saves a line, not
  memory: the whole PDF is built before it returns. See *Memory* under *Performance*.
- `GetPageCount` reads the cross-reference and the page tree, not the pages' content.
- `Merge` and `Split` read files of any producer: cross-reference streams and object streams, files
  encrypted with an empty user password, and damaged ones whose cross-reference the reader rebuilds by
  scanning. The result keeps the first document's information, joins the outlines (a merge), and keeps
  the named destinations whose pages it keeps; each page carries only the objects it reaches. A file with
  a user password is not opened. An unreadable file, or a split range outside the document, throws a
  `PdfRenderException`.
- There is no `RenderAsync`. Rendering is CPU work: on a server, call `Render` on the request's own
  thread. Wrapping it in `Task.Run` frees no thread, it only adds a hop. `PdfBatch` is asynchronous
  because it renders several documents at once.

---

## Basic example

```csharp
using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf;

var doc = new DocumentBuilder()
    .Title("Sample")
    .Page(p => p
        .Heading("Hello, PDF")
        .Paragraph(new TextNode { Content = "Rendered by Pragmatic." }))
    .Build();

using var fs = File.Create("sample.pdf");
PdfRenderer.RenderTo(fs, doc);
```

---

## Nodes supported

| Node | Effect in PDF |
|------|---------------|
| `TextNode` | Text run, formatted by its `NodeStyle`; see *Styles and fonts* |
| `HeadingNode` | Heading with auto-generated bookmark (for TOC); its `Children`, when set, replace `Content` |
| `ParagraphNode` | Block-level paragraph with inline children |
| `TableNode` | Table with header row, optional styling |
| `ImageNode` | Raster image (PNG, JPEG) with width/height/alt |
| `BarcodeNode` | Barcode drawn as vector shapes (default QR code; several types supported) |
| `HyperlinkNode` | Clickable link inside the PDF |
| `TocNode` | Table of contents built from heading bookmarks |
| `PageBreakNode` | Starts a new page |
| `Spacer`, `HorizontalRule` | Layout separators |
| `FieldNode` | Dynamic field: `FieldType.Page`, `NumPages`, `Date`, etc. |
| `BookmarkNode` | Named anchor for internal navigation |
| `FootnoteNode` | Footnote marker + footer entry on the same page |

Fields are resolved during rendering; you don't supply current-page information:

| `FieldType` | Shows |
|---|---|
| `Page` | The page's number, or its label when its section sets one (see *Page labels*) |
| `NumPages` | The document's page count |
| `SectionPage`, `SectionPages` | The page's number within its `DocumentPage`, and that section's page count |
| `Date`, `Time` | `PdfRenderOptions.Now`, in `Format` when set |
| `FileName` | The file name, when there is one |
| `Title`, `Author` | The document's `Title` and `Author` |

---

## Styles and fonts

The engine applies `NodeStyle` where the DOCX renderer does:

- **On the text**, the run formatting: `FontFamily`, `FontSize` (points), `FontWeight`, `Italic`,
  `Underline`, `Strikethrough`, `VerticalPosition`, `Color` and `HighlightColor`.
- **It cascades, as in CSS.** Run formatting set on a `HeadingNode`, `ParagraphNode` or `HyperlinkNode`
  applies to the text inside it. A `TextNode`'s own style wins, property by property, where both set
  one. A heading's `Content` takes its heading's style; a heading built from `Children` renders them
  instead, each a run that completes the heading's style, as in DOCX.
- **On a block** (a `TextNode` on its own, a `ParagraphNode`, `HeadingNode`, `HyperlinkNode` or
  `ImageNode`), `TextAlign`. Alignment does not cascade: a `TextNode` inside a paragraph takes the
  paragraph's alignment, not its own.

```csharp
page.Add(new ParagraphNode
{
    Style = new NodeStyle { FontFamily = "Georgia", Color = "#666" },
    Children =
    [
        new TextNode { Content = "Due " },                                                    // Georgia, grey
        new TextNode { Content = "today", Style = new NodeStyle { Color = "#C00000" } },    // Georgia, red
    ]
});
```

`Color` is a hex value, with or without the `#` (`#666`, `1F4E79`). `HighlightColor` is a hex value or
an OOXML highlight name (`yellow`, `lightGray`, `none`). For print, every colour property also takes
process CMYK and spot colours, each ink from 0 to 1 or as a percentage:

```csharp
new NodeStyle { Color = "cmyk(1, 0, 0, 0)" }                                        // process cyan
new NodeStyle { BackgroundColor = "spot(\"PANTONE 185 C\", 40%, cmyk(0, 91%, 76%, 0))" }  // the ink at 40% tint
```

A spot colour names its ink (in double quotes when the name holds a comma), the tint, and the CMYK that
stands for the ink at full tint. The PDF writes CMYK with `k`/`K`, and a spot as a `Separation` colour
space with that CMYK as its alternate, so a press with the ink uses it and any other reader shows the
alternate; one ink given two different alternates fails the render. Under PDF/A, whose output intent is
sRGB, a CMYK or spot colour fails the render. DOCX shows both converted to RGB without a profile. A
colour that is none of these fails the render with a `PdfRenderException` instead of being dropped.

The layout half of `NodeStyle` applies too: `LetterSpacing`, `LineHeight` and `FirstLineIndent` on a
paragraph; margins, padding, borders and background on a block or a container; and on a table the
border style, width and colour, a cell's own borders, shading and vertical alignment. Border widths and
a `HorizontalRule`'s thickness are in millimetres, like every other dimension of the model.

### Pagination

Five properties of `NodeStyle` decide where a block breaks, and the engine honours them:

| Property | Effect |
|---|---|
| `PageBreakBefore` | The block starts a new page, unless it is already at the top of one |
| `KeepTogether` | A block that would break across pages moves whole to the next one. A block taller than a page still breaks: it starts where it is |
| `KeepWithNext` | The block goes on the page where the next block starts: with a chain of them, all move together with the start of the block they lead to (its first line, a table's header and first row) |
| `Orphans` | At least this many of a paragraph's lines stay at the foot of a page when it breaks; otherwise it starts on the next page |
| `Widows` | At least this many lines go to the next page when a paragraph breaks; the page gives up lines to make them |

Headings already keep with what follows them. `KeepTogether` and `KeepWithNext` apply to every block
(paragraphs, tables, lists, containers, images); `Orphans` and `Widows` to text blocks, which break by
line. A paragraph with fewer lines than the two together does not break.

**Fonts** come from three places, searched in this order for a family:

1. `PdfRenderOptions.CustomFonts`: TrueType or OpenType files (CFF outlines included) the document can
   name by family. A file that is not a font fails the render with a `PdfRenderException` that names its
   index.
2. The fonts installed on the machine, read from its font directories (on Linux `/usr/share/fonts` and
   `/usr/local/share/fonts`, without fontconfig).
3. Noto Sans Regular and Bold, packaged with the renderer, so a machine with no fonts at all still
   renders.

Text with no `FontFamily` is set at 11 pt in the first of Noto Sans, Segoe UI, Helvetica, Arial,
Liberation Sans and DejaVu Sans that is found. `PreferPackagedFonts = true` puts the packaged Noto Sans
first for every family, so every machine renders the same bytes; set it, with `Now`, for output you
compare byte for byte.

### Options

| `PdfRenderOptions` | Effect |
|---|---|
| `CustomFonts` | Font files the document can name; see above |
| `MaxImageDimension` | An image wider or taller than this, in pixels, is resampled to fit before it is embedded; 0, the default, keeps every image as it is |
| `ImageQuality` | JPEG quality of an image resampled because of `MaxImageDimension` (default 85); a PNG is resampled losslessly |
| `Now` | The moment `Date` and `Time` fields show; the current time when null. The file's creation date is the model's `CreatedDate`, written only when set |
| `Culture` | The culture fields are formatted in; invariant when null |
| `Compression` | How content, font and image streams are compressed (default `Flate`). Compressed, the file's other objects go into object streams under a cross-reference stream (PDF 1.5); with `None` every object is written on its own, under a classic cross-reference table, so the file reads as text |
| `PreferPackagedFonts` | Resolve every family through the packaged Noto Sans first |
| `Encryption` | Writes the file under AES-256 with the passwords and permissions given (a `PdfEncryption` from `Pragmatic.Pdf`); plain when null |
| `Conformance` | `PdfA1b`, `PdfA2b`, `PdfA2u`, `PdfA2a`, their PDF/A-3 forms, or `PdfA4` for an archival file: an sRGB output intent, the `pdfaid` schema in XMP, a CIDSet in every font, printable annotations. A CMYK image or colour, or an `Encryption`, then fails the render ([Archival files](/modules/documents/pdf-files/#archival-files-pdfa)). `PdfX4` for print: a CMYK output intent, trim and bleed boxes, the `pdfxid` schema ([Print files](/modules/documents/pdf-files/#print-files-pdfx-4)). `PdfUA1` for an accessible file: the `pdfuaid` schema, and a render that fails on a document without a title or a language, or an image without `Alt` ([Accessible files](#accessible-files-pdfua)) |
| `OutputIntent` | The press's CMYK ICC profile and its condition's name (a `PdfOutputIntent`), which `PdfX4` requires and nothing else takes |
| `FacturX` | A Factur-X or ZUGFeRD invoice: its CII XML, embedded as `factur-x.xml` and declared in the `fx` XMP schema, under `PdfA3b` ([Factur-X](/modules/documents/pdf-files/#factur-x-and-zugferd-invoices)) |
| `Attachments` | Files embedded in the document and associated with it (`PdfAttachment` from `Pragmatic.Pdf`), such as an invoice's XML, after the model's own `DocumentModel.Attachments` (a name given twice is listed once, with the later file, and both stay associated); refused under PDF/A-1, PDF/A-2 and PDF/X-4, which allow none here |

---

## Page configuration

```csharp
var doc = new DocumentBuilder()
    .Size(PageSize.A4)            // A4, A3, A5, Letter, Legal, Custom
    .Landscape()
    .WithMargins(new Margins { Top = 20, Right = 20, Bottom = 20, Left = 20 })   // or Margins.Default / Narrow / None
    .Page(p => { /* ... */ })
    .Build();
```

Margins and node dimensions are in **millimetres**. `PageSize.A4` is 210 × 297 mm; `Margins.Default` is 25 mm on every side.

A `DocumentPage` can set its own `PageSize` and `Orientation`; its pages then take that size, and the
document's applies to the rest.

`DocumentModel.Bleed` (and a page's own `DocumentPage.Bleed`) is the margin, in millimetres, that
artwork runs past the trimmed edge. A page with a bleed is written with a `TrimBox` at the page size and
a `BleedBox` and `MediaBox` that bleed wider on every side; under PDF/X-4 every page has a `TrimBox`,
with or without one.

### Headers and footers

```csharp
.Page(p => p
    .Header(
        new TextNode { Content = "Pragmatic Quarterly Report", Style = new NodeStyle { FontSize = 9, Color = "#666" } })
    .Footer(
        new TextNode { Content = "Page " },
        new FieldNode { FieldType = FieldType.Page },
        new TextNode { Content = " of " },
        new FieldNode { FieldType = FieldType.NumPages })
    .Heading("Introduction")
    .Paragraph(...))
```

Header and footer nodes repeat on every page of the same `Page` block.

### Page labels

A `DocumentPage` can number its pages its own way: front matter in roman numerals, annexes with a
prefix. The file carries the labels (`/PageLabels`), so a reader shows them in its page box, and a
`Page` field shows the label instead of the number.

```csharp
.Page(p => p.Label(PageLabelStyle.LowerRoman).Paragraph(...))             // i, ii, iii
.Page(p => p.Label(PageLabelStyle.Decimal).Paragraph(...))                // 1, 2, 3 …
.Page(p => p.Label(PageLabelStyle.UpperAlpha, "Annex ", start: 2).Paragraph(...))   // Annex B, Annex C
```

A section without a label continues the labels of the one before; with none anywhere, pages are plain
numbers and the file carries no labels. `PageLabelStyle.None` shows the prefix alone.

A table of contents lists the page **numbers** of its headings, not their labels.

### Watermarks

`DocumentModel.Watermark` marks every page; a `DocumentPage`'s own replaces it on that section's pages.

```csharp
new DocumentBuilder()
    .Watermark(new Watermark { Text = "DRAFT" })                                       // grey, 72 pt, at 45°, under the content
    .Page(p => p.Watermark(new Watermark { Image = "resource:logo", Size = 80, Opacity = 0.1, Rotation = 0 }))
```

A watermark is text or an image (`Image` takes the same sources as an `ImageNode`), drawn at `Opacity`
(0.15 by default), turned `Rotation` degrees counter-clockwise about its centre, placed at `Anchor`
inside the margins, under the content or over it (`Layer`). `Size` is the text's size in points, or the
image's width in millimetres. It is an artifact of pagination: a screen reader skips it. A watermark
that sets both text and image, or neither, or an opacity outside 0 to 1, fails the render with a
`PdfRenderException`.

### Attachments

`DocumentModel.Attachments` embeds files in the PDF, each associated with the document with a
relationship (`Source`, `Data`, `Alternative`, `Supplement`, or `Unspecified` by default): the XML of an e-invoice, the data behind a
report. Under PDF/A-3 they are the associated files the standard defines; PDF/A-2 allows none, and the
render fails before writing anything.

```csharp
new DocumentBuilder()
    .Attach(new DocumentAttachment
    {
        FileName = "invoice.xml", MimeType = "text/xml", Content = Encoding.UTF8.GetBytes(xml),
        Relationship = AttachmentRelationship.Data, Description = "The invoice as data",
    })
```

---

## Tables

```csharp
.Table(t => t
    .HeaderRow("Item", "Quantity", "Unit Price", "Total")
    .Row("Consulting", "10 h", "€150", "€1500")
    .Row("Implementation", "40 h", "€120", "€4800")
    .Row("QA", "12 h", "€90", "€1080"))
```

Tables size their columns automatically. For manual widths or per-cell styling, build the `TableNode` / `TableCell` directly rather than via the `HeaderRow`/`Row` shortcuts.

---

## Table of contents

```csharp
.Page(p => p
    .Toc(maxLevel: 3, title: "Contents"))
.Page(p => p
    .Heading("Chapter 1", level: 1)
    .Paragraph(...)
    .Heading("Section 1.1", level: 2)
    .Paragraph(...))
.Page(p => p
    .Heading("Chapter 2", level: 1)
    .Paragraph(...))
```

The TOC is generated during rendering by walking the heading bookmarks that appeared before it. Each entry includes the heading text and the target page number.

Limitations:
- `TocNode` must appear **before** the headings it references in document order
- Page numbers are resolved after layout, so very long headings that wrap differently than expected may shift page numbers
- Entries show page numbers, not page labels

---

## Images

`PdfResources` is a dictionary of image bytes (PNG or JPEG) by name, and a node names the image as
`resource:name`. A base64 `data:` URI works too, as in DOCX:

```csharp
var resources = new PdfResources { ["logo"] = File.ReadAllBytes("assets/logo.png") };

var doc = new DocumentBuilder()
    .Page(p => p.Image("resource:logo", width: 40, height: 20))
    .Build();

PdfRenderer.RenderTo(fs, doc, resources);
```

`PdfResources` holds images only; fonts go in `PdfRenderOptions.CustomFonts`. An image the renderer
cannot find or decode fails the render with a `PdfRenderException`; see *Known limitations* for the
sources it does not accept. A JPEG is embedded as it is; a PNG is decoded (interlaced ones included) and
its alpha channel becomes a soft mask. The same image used twice is written once.

---

## Barcodes and QR codes

```csharp
.Barcode("https://pragmaticdesign.net", type: BarcodeType.QrCode)
.Barcode("1234567890128", type: BarcodeType.Ean13)
```

Available types include `QrCode`, `Code128`, `Code39`, `Ean13`. The barcode renders at a default size; set it explicitly via `BarcodeNode { Width = 120, Height = 120 }`.

The renderer draws the code itself, as vector shapes, from the node's value: no image of it goes in
`PdfResources`, and it stays sharp at any zoom. Each type is read back by an independent decoder in the
module's tests.

---

## Performance

- The renderer is deterministic: with `Now` fixed and `PreferPackagedFonts` set, the same model gives
  byte-identical output on any machine, which makes PDFs snapshot-testable. Without them a date field
  and the machine's fonts can differ.
- `PdfOperations` against the native engine it replaced (#851), on a 72-page and a 28-page file (Ryzen 9
  9950X, .NET 10, `PageOperationBenchmarks` and `pages-memory` in the Documents benchmarks):

  | | Time, native → managed | Bytes held at once, native → managed |
  |---|---:|---:|
  | Page count | 603 µs → 87 µs | 686 KB → 68 KB |
  | Split, 31 pages | 1,708 µs → 263 µs | 1.43 MB → 466 KB |
  | Merge, 100 pages | 2,027 µs → 791 µs | 3.44 MB → 2.49 MB |

  The native figure is exact (a counting allocator around the same Rust code). The managed one is an
  upper bound: every byte the operation allocates, dead or alive, plus the most it held rented from the
  shared array pool. What BenchmarkDotNet reports as *Allocated* is higher for the managed engine (merge
  916 KB against 572 KB, split 268 KB against 194 KB), because the native engine's own memory is outside
  the managed heap and only its returned array is counted.
- A process merging in a loop holds more working set than the native engine did (about 13 MB against 7 MB
  over 100 merges): that is the garbage collector's first-generation budget, which the host sets, not
  memory the operation keeps.
- A render gives its memory back when it returns, so a process that renders many documents holds one
  render's peak, not their sum: a test renders seven documents in a row and bounds the median growth.

---

## Tagged structure

Every rendered file is tagged (ISO 32000-1 §14.8), so a screen reader or a text extractor reads it in the order
it was written, not in the order it was painted:

- a structure tree under one `Document` element: headings as `H1`–`H6`, paragraphs as `P`, lists as
  `L`/`LI` with the marker in `Lbl` and the text in `LBody`, images and barcodes as `Figure` (the image's `Alt`,
  the code's value), footnotes as `Note` with an `/ID`;
- tables as `Table`, a `TR` per row, the header row's cells as `TH` heading their column (`/Scope /Column`), the
  others as `TD`, each with the rows and columns it spans; a header repeated on the pages a table continues on is
  an artifact, so a reader meets it once;
- the table of contents as `TOC`, a `TOCI` per entry;
- a link as a `Link` element holding its text and, by an object reference, the annotation over it, which names
  the element back (`/StructParent`) and carries the text as its `/Contents`; a page with links orders its
  annotations by the structure (`/Tabs /S`);
- everything painted on a page is either content an element owns or an artifact: block frames, rules, cell
  backgrounds and borders are artifacts, and the running header and footer are pagination artifacts;
- a page number painted at the end belongs to the paragraph it sits in;
- `/MarkInfo` says the file is tagged, the document's `Language` is the catalog's `/Lang`, and a document with a
  title asks viewers to show it in place of the file name.

The model has no language per node, so `/Lang` is written for the document only.

`PdfDocument.ReadStructure()` in `Pragmatic.Pdf` reads the tree back, each element with its text
([Existing PDF files](/modules/documents/pdf-files/#read-the-structure-of-a-tagged-file)).

### Accessible files (PDF/UA)

`Conformance = PdfConformance.PdfUA1` claims PDF/UA-1 (ISO 14289-1) in the `pdfuaid` schema. What the standard
asks of the document, the engine cannot make up, so the render fails before anything is written, naming what is
missing: a document without a `Title` or a `Language`, or an image without `Alt` (`The image 'resource:logo' has
no alternative text…`). `PdfA2a` and `PdfA3a` claim the accessible level of PDF/A on the same tagged file, and
`PdfA2u`/`PdfA3u` that its text maps to Unicode, which every rendered file does. A rich sample (headings, nested
lists, a table that breaks across pages, images, links, a footnote, a table of contents) passes veraPDF at
PDF/UA-1, PDF/A-2a, 2u, 3a and 3u in CI.

---

## Platform support

Rendering runs wherever .NET runs: `PdfRenderer.IsSupported` is `true` on every platform, and stays for
code that probed it.

So do `PdfOperations` (merge, split, page count) and `PdfBatch.RenderAndMergeAsync`, which merges: the
package ships no native library.

---

## Known limitations

- No full CSS/HTML input: feed the document model directly.
- No form fields or digital signatures while rendering: open the rendered file with `PdfDocument` and call `AddFields`
  or `Sign` ([Existing PDF files](/modules/documents/pdf-files/#forms)).
- PDF/A-2 and 3 (levels b, u and a) and PDF/UA-1 only: no PDF/A-1 or 4, no PDF/UA-2.
- No language per element: the model carries one language, the document's.
- No bidirectional text or Arabic shaping: right-to-left scripts are not laid out correctly yet.
- `ImageNode.Source` for PDF is a `resource:name` (from `PdfResources`) or a base64 `data:` URI. A file
  path, a remote URL or a name that is not in the resources fails the render with a
  `PdfRenderException`; only Email takes a URL, which the mail client fetches.

---

## Related

- [docx-rendering.md](/modules/documents/docx-rendering/): same document model, DOCX output
- [markup-parser.md](/modules/documents/markup-parser/): `.pdxdoc` markup → `DocumentTemplate`
- [templating.md](/modules/documents/templating/): bind data into templates before rendering
