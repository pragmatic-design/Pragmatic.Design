---
title: "Existing PDF Files"
description: "The `Pragmatic.Pdf` package works on PDF files that already exist: a contract a customer uploads, an invoice another"
editUrl: https://github.com/pragmatic-design/Pragmatic.Design/edit/main/Pragmatic.Documents/docs/pdf-files.md
sidebar:
  order: 7
---
The `Pragmatic.Pdf` package works on PDF files that already exist: a contract a customer uploads, an invoice another
system wrote. `PdfDocument` opens one, tells you what it holds, gives its text and images, draws its pages as images, and edits it: pages arranged,
turned and cropped, stamps, annotations, form fields read, filled, added and flattened, signatures added and verified,
files embedded and read back, saved after the original bytes or as a new file, encrypted or plain. It is managed .NET, with no native library, and it
assumes the file may be hostile: every bound on what a file may cost is part of the API.

Rendering a `DocumentModel` to a new PDF is the other package, `Pragmatic.Documents.Pdf`
([PDF rendering](/modules/documents/pdf-rendering/)).

---

## Open a file

```csharp
using Pragmatic.Pdf;

var opened = PdfDocument.Open(File.ReadAllBytes("contract.pdf"));
if (!opened.TryGetValue(out var document))
{
    Console.WriteLine($"Not opened: {opened.Error.Reason}");
    return;
}

Console.WriteLine($"{document.PageCount} pages, '{document.Metadata.Title}'");
foreach (var page in document.Pages)
    Console.WriteLine($"page {page.Number}: {page.CropBox.Width} x {page.CropBox.Height} pt, turned {page.Rotation}°");
```

`Open` takes the file as `ReadOnlyMemory<byte>` or a `Stream`; `OpenAsync` reads a stream asynchronously, which is the
form for a request body, since ASP.NET Core does not let one be read synchronously. A stream is read from its position
to its end and is not closed.

```csharp
public sealed class PdfDocument
{
    public static Result<PdfDocument, PdfOpenError> Open(ReadOnlyMemory<byte> data, PdfOpenOptions? options = null);
    public static Result<PdfDocument, PdfOpenError> Open(Stream stream, PdfOpenOptions? options = null);
    public static Task<Result<PdfDocument, PdfOpenError>> OpenAsync(Stream stream, PdfOpenOptions? options = null,
        CancellationToken cancellationToken = default);

    public int PageCount { get; }
    public IReadOnlyList<PdfPageInfo> Pages { get; }  // Number, MediaBox, CropBox, Rotation
    public PdfMetadata Metadata { get; }              // Title, Author, Subject, Keywords, Creator, Producer, Created, Modified, Xmp
    public bool IsEncrypted { get; }
    public bool WasRepaired { get; }

    // Below: text and images extracted; pages, stamps, annotations edited; forms read, filled, added, flattened; the two ways to save.
}
```

What opening does:

- **Damaged files are repaired**, as readers do: when the cross-reference data is missing or points at the wrong
  offsets, the file is scanned for its objects and the table rebuilt, and so it is when the table leads to a page tree
  with no page (an entry marked free, an xref stream that decodes out of step). `WasRepaired` says so; the document is
  then what a reader shows, which may not be all the writer meant. A file whose `/Encrypt` entry is not a dictionary is
  refused as damaged, where MuPDF opens it as not encrypted: its streams are still encrypted, so read as plain they
  would be noise, and a blank page would pass for the document.
- **Streams are decoded** in every standard filter (Flate and LZW with their predictors, ASCIIHex, ASCII85, RunLength,
  CCITT fax, JBIG2; JPEG and JPEG 2000 images are decoded when drawn), and in `BrotliDecode`, the proposed extension to
  ISO 32000-2, with the predictors of Flate.
- **Encrypted files are decrypted** with the standard security handler: RC4 (40 and 128 bit), AES-128 and AES-256. A
  file encrypted only to carry permissions, with an empty user password, opens without one; otherwise pass the user or
  the owner password in `PdfOpenOptions.Password`. An AES-256 password is prepared with SASLprep (RFC 4013), as ISO
  32000-2 asks, so a password with a non-ASCII space or a decomposed accent opens a file another implementation wrote.
  A file encrypted for certificates (the public-key handler, `/Adobe.PubSec`) opens with a recipient's certificate and
  its RSA private key in `PdfOpenOptions.Certificate`. A file whose embedded files alone are encrypted asks for the
  password when it is opened, not when an attachment is read.
- **Pages carry what they inherit** from the page tree. `MediaBox` is US Letter when the file names none or one with
  no area; `CropBox` is the media box when the file names none, one with no area, or one outside the media box, and is
  clipped to it; `Rotation` is 0, 90, 180 or 270. A crop box with no area is a damage the standard leaves to the
  reader: the media box follows pdf.js, where MuPDF takes US Letter.
- **Metadata** is the document information dictionary, its text decoded from PDFDocEncoding or UTF-16, its dates with
  their offsets, and the XMP packet of the catalog as text.

A `PdfDocument` holds the whole file in memory and parses objects on demand. It is not safe for use by several threads at
once.

## When a file does not open

`Open` never throws for a file it cannot read: it returns a `PdfOpenError`, an `Error` from `Pragmatic.Result`, whose
`Failure` says what to do about it.

| `Failure` | `Code` | What happened |
|---|---|---|
| `NotAPdf` | `PDF_NOT_A_PDF` | No `%PDF` header in the first kilobyte |
| `Damaged` | `PDF_DAMAGED` | A PDF too damaged to read even after repair: no catalog, no page tree |
| `PasswordRequired` | `PDF_PASSWORD_REQUIRED` | Encrypted, and no password was given |
| `WrongPassword` | `PDF_WRONG_PASSWORD` | The password given is neither the user nor the owner password |
| `UnsupportedSecurity` | `PDF_UNSUPPORTED_SECURITY` | Encrypted by a handler this library does not have (a plug-in), or with a method it does not implement |
| `CertificateRequired` | `PDF_CERTIFICATE_REQUIRED` | Encrypted for certificates, and no certificate was given |
| `NotARecipient` | `PDF_NOT_A_RECIPIENT` | The certificate given is not one the file is encrypted for, or comes without its private key |
| `LimitExceeded` | `PDF_LIMIT_EXCEEDED` | The file went past one of the limits below; `Limit` names which |

`Reason` says what was found, for a person. The status code is 422.

```csharp
var opened = PdfDocument.Open(bytes);
if (opened.TryGetError(out var error) && error.Failure == PdfOpenFailure.PasswordRequired)
    opened = PdfDocument.Open(bytes, new PdfOpenOptions { Password = AskForPassword() });
```

Exceptions are for programmer error only: a null stream, a limit set to zero.

## Limits against hostile files

A PDF can be built to cost far more than its size: a few kilobytes of Flate data that expand to gigabytes, arrays nested
until the parser runs out of stack, a page tree of millions of entries. Each of those is bounded by `PdfReadLimits`, and a
file that goes past a bound is refused with `LimitExceeded`, never with a hang or an out-of-memory crash.

| Limit | Default | Bounds |
|---|---|---|
| `MaxFileSize` | 512 MiB | The file. A stream that says it is longer is refused before it is read; one that does not say is refused at the first byte over |
| `MaxObjectDepth` | 256 | Arrays and dictionaries nested inside one object |
| `MaxStreamLength` | 256 MiB | One stream's data as the file holds it |
| `MaxDecodedLength` | 512 MiB | What one stream decodes to: checked while it decodes, so a decompression bomb stops before its output is allocated. Also the content one page's text is read from, every form it draws counted each time it is drawn, and the pixels an image may decode to |
| `MaxPageCount` | 100,000 | Pages in the page tree |
| `Timeout` | 30 s | One operation, opening included; `Timeout.InfiniteTimeSpan` for none |

The defaults admit every ordinary document. Tighten them for an upload endpoint, or raise one for a file known to be
larger:

```csharp
var options = new PdfOpenOptions
{
    Limits = new PdfReadLimits { MaxFileSize = 20 * 1024 * 1024, Timeout = TimeSpan.FromSeconds(5) },
};
var opened = await PdfDocument.OpenAsync(request.Body, options, cancellationToken);
```

The clock runs only while an operation does: a document held open between operations does not time out.

The suite holds this as a contract: a test per limit, and four hundred mutations of a real file (bytes flipped, the file
cut short, a chunk removed, a run overwritten) that each open or are refused, and give their text and images or a typed
error, within five seconds. Drawing is held to the same: a thousand mutations of each of nine files, each built to reach
one part of the renderer (paths, shadings, tiling patterns, transparency, text, images, colour spaces, annotations and
optional content), are drawn, annotations included, with a two-second timeout; each is drawn or ends in a typed error,
within three seconds. The fuzz harness in `fuzz/Pragmatic.Documents.Fuzz` runs the open under coverage guidance
(`pdf-open`), and the drawing (`pdf-render`), and keeps each input that found a defect as a regression the suite replays.

## Extract text, images and fonts

```csharp
var text = document.ExtractText();          // every page, separated by '\f'
var first = document.ExtractText(1);
foreach (var image in document.ExtractImages().Value)
{
    if (image.Jpeg is { } jpeg)
        File.WriteAllBytes($"{image.Name}.jpg", jpeg.ToArray());   // the JPEG as embedded, byte for byte
    else if (image.ToPng().TryGetValue(out var png))
        File.WriteAllBytes($"{image.Name}.png", png);
}
```

**Text** comes in the order the page's content shows it: a space where two pieces of text leave a gap on the same
baseline, a line break where the baseline moves. It is the text for search, indexing and checks. Characters are found
through the font's ToUnicode map when it has one, else its encoding: the standard ones, Differences, the encoding of the
embedded program (a Type 1 program's own, a TrueType `cmap`, a CFF charset), or for a composite font the predefined CMap
it names (the Adobe CJK ones, horizontal and vertical) and the character collection behind it. A glyph none of those
names takes its room and gives no character.

### Positions, words and lines

```csharp
var page = document.ExtractPageText(1).Value;
foreach (var character in page.Characters)
    Console.WriteLine($"{character.Text} at {character.Box} in {character.FontName} {character.FontSize}pt");
foreach (var line in page.Lines)
    Console.WriteLine($"{line.Box}: {line.Text}");

var columns = document.ExtractPageText(1, new PdfTextOptions { ReadingOrder = PdfReadingOrder.Columns }).Value;
```

`ExtractPageText` gives every character the page shows with its box, the origin on its baseline, the baseline's angle,
the font and its size as drawn, the colour, the rendering mode (an invisible character is the text layer over a scanned
page) and whether the font writes vertically. Coordinates are points in the page's default user space, origin at the
bottom left, before its `/Rotate`. The characters form `Words` and `Lines`, each with its box and the range of what it
holds, and `Text` is the lines in order.

A box is as wide as the glyph's advance and as tall as the font's ascent and descent, taken from the font descriptor or,
for a standard font, its metrics. The positions are checked against MuPDF's on files of four producers: origins and left
and right edges agree within a quarter of a point. Top and bottom depend on where each reader takes a font's ascent from.

`PdfReadingOrder.Content`, the default, keeps the lines in the order the content shows them. `Columns` cuts the page
along its blank bands (XY-cut): at the gutters between columns first, read left to right, then between blocks, read top
to bottom. Use it for multi-column pages whose producer wrote the columns interleaved. It orders horizontal text only: a
page of vertical columns reads in content order.

What annotations and form fields draw is not the page's content and is not in either text: a field's value is read with
the [form](#forms) API.

### Images

**Images** are the image XObjects the pages hold, directly or inside forms, each listed once, on the first page that holds
it, then each page's inline images in content order (`IsInline`, with an empty `Name`). `Data` is what the file stores
once the standard filters are undone: raw samples, or the encoded image when the file keeps it encoded (`Filter` says
which: a JPEG is `DCTDecode`, a JPEG 2000 image `JPXDecode`, and `Jpeg` hands a JPEG back as a file). A scanned page
coded as a fax (`CCITTFaxDecode`, Group 3 or 4) or in JBIG2 (`JBIG2Decode`) is decoded to one-bit samples.

`ToPng` converts what the renderer draws: 1, 2, 4, 8 and 16 bits a component, in gray, RGB, CMYK, ICC-based, indexed,
Lab, Separation and DeviceN spaces, with a decode array and a colour-key mask applied, stencil masks, JPEGs and JPEG 2000
images, with a soft mask as transparency. An image it cannot convert returns a `PdfImageError` that names why, and the
samples are still in `Data`.

### Fonts

```csharp
foreach (var font in document.ReadFonts().Value)
{
    Console.WriteLine($"{font.Name} ({font.Subtype}) on page {font.Page}, embedded: {font.IsEmbedded}");
    if (font.Program is { } program)
        File.WriteAllBytes($"{font.Name}.{font.ProgramFormat}", program.ToArray());
}
```

`ReadFonts` lists each font the pages use once, on the first page that uses it: those of the pages, of the forms they
draw, of Type 3 glyphs and of annotation appearances. `Name` drops a subset's tag (`IsSubset` says there was one), and
`Program` is the embedded font file with its filters undone, in the format `ProgramFormat` names: Type 1, TrueType, CFF,
CID-keyed CFF or OpenType.

All of these read the document as edited: a stamp's text and image are in what they return.

## Read the structure of a tagged file

```csharp
var tree = document.ReadStructure().Value;
if (!tree.IsTagged)
    return;                                            // no /MarkInfo /Marked: the tree, if any, may be partial
foreach (var element in tree.Elements[0].Children)     // usually one Document at the top
    Console.WriteLine($"{element.StandardType}: {element.Text}");
```

A tagged file (ISO 32000-1 §14.8) carries its logical structure beside the page content: headings, paragraphs, lists,
tables, figures, links, in reading order. `ReadStructure` gives it back as a tree of `PdfStructureElement`:

- `Type` as the file writes it, and `StandardType`, the standard type the file's role map leads to (a producer's own
  `Heading` mapped to `P` reads as `P`);
- `Title`, `Alt` (what a screen reader says for a figure), `ActualText`, `Language`, `Id`, and the `Page` its content is on;
- `Text`: the text of the content it owns and of its children's, set out as `ExtractText` sets out a page. Running
  headers, page numbers and anything else marked as an artifact are in no element's text;
- `Children`, `Content` (the pieces of page content it owns, by page and MCID), and `Annotations`: a link element
  holds the link annotation over its text, read as `ReadAnnotations` reads it.

The tree also says whether the file declares itself tagged and its language. A file with no tree gives an empty one. An
element a damaged file lists twice, or inside itself, is read once, where it is first reached. Content a reference places
in a form XObject's own stream (`/Stm`) is not listed. The read follows the document as edited.

## Draw a page as an image

```csharp
if (document.RenderPageToPng(1, new PdfPageRenderOptions { Dpi = 150 }).TryGetValue(out var png))
    File.WriteAllBytes("page-1.png", png);

using var pixels = document.RenderPage(1, new PdfPageRenderOptions { Width = 800 }).Value;   // 8-bit RGBA, for a check

var signed = document.RenderPageToPng(1, new PdfPageRenderOptions { Dpi = 150, Annotations = true });  // fields and signatures drawn over it
var thumbnails = document.RenderThumbnails(200);   // a PNG of every page, each fitted within 200 x 200
```

A page is drawn as a viewer shows it: its crop box, turned by its rotation, on white, each unit of its space as many
points as its `UserUnit` says (1 when it has none). Its size is `Dpi` (72 by default, one pixel to a point), or
`Width`, `Height` or both, which the page fits within with its proportions kept. A page that would need more pixels
than `MaxDecodedLength` allows returns a `PdfReadError` with `Limit` `DecodedLength`; the content drawn counts against
that limit and the timeout like the text read.

What is drawn now: paths filled, stroked (caps, joins, dashes, hairlines) and used as clips; colours in every space: the
device ones, ICC-based ones converted to sRGB through the profile (grey, RGB and CMYK, for colours and images alike),
indexed tables, Separation and DeviceN through their tint transforms (sampled, exponential, stitching and PostScript
functions), and CIE L\*a\*b\*; shadings of all seven types, painted by `sh` or as shading patterns, and tiling patterns,
coloured and uncoloured, for fills, strokes and text; constant opacity, line settings, blend modes (all sixteen) and soft
masks (luminosity and alpha, with a transfer function) from an `ExtGState`; forms that are transparency groups put on the
page as a whole; optional content, shown or hidden as the document's default configuration says, in marked content and
in the `/OC` entry of a form or an image; images in every filter the reader decodes (raw samples at any depth, JPEG,
JPEG 2000, CCITT, JBIG2), with their decode arrays, stencil masks, soft masks in any of those filters and colour-key
masks; inline images; forms,
through their matrix and bounding box. An image that cannot be drawn is left out, and the rest of the page is drawn.

Text is drawn in the font the file embeds: TrueType, OpenType, bare CFF (simple or CID-keyed) and Type 1 programs, and
Type 3 fonts, whose glyphs are content streams of their own. Every text-state setting applies (character and word
spacing, horizontal scaling, leading, rise, `TJ` adjustments), horizontal and vertical writing, and each render mode,
fill, stroke, invisible and the clipping ones. A font the file does not embed, or embeds too damaged to read, is drawn in
a face the package carries: Liberation Sans, Serif or Mono (metric-compatible with Helvetica, Times and Courier), in the
weight and slant its name and descriptor ask for, each glyph stretched to the width the file states for it. A
`CIDFontType2` the file does not embed, in the Identity ordering and with no ToUnicode map, names its glyphs by their ids
in the face it was written in: those are read in the order of the 258 standard Macintosh glyph names, less the no-break
space and the Apple logo for the Windows core faces (Arial, Times New Roman, Courier New), which leave those two out. A
glyph past that order draws nothing. A ToUnicode entry that names `Identity-H` instead of holding a CMap, which the
standard does not define, makes each code its own character, as MuPDF reads it.

Annotations and form fields are drawn when `Annotations` is set, and only then: by default a page is what its content
draws. Each is drawn from its normal appearance stream (the state `/AS` names, for a checkbox or a radio button), its
bounding box carried through its matrix and fitted to the annotation's rectangle, as the standard places it. An
annotation that is hidden, marked not to be viewed, a popup, or in optional content that is off is not drawn. One with no
appearance stream draws nothing: appearances are not built from a field's value, so a file that asks a viewer to build
them (`NeedAppearances`) shows what it carries. `RenderThumbnails(size)` draws every page fitted within `size` pixels
square, as PNG; `annotations: true` draws them on the thumbnails too.

Not as the standard describes:

- DeviceCMYK without a profile is converted by taking each ink from white; calibrated grey and RGB are drawn as the
  device spaces.
- Every transparency group is drawn as isolated and not knockout, and a group is drawn into a layer of its own only when
  a blend mode, an opacity or a soft mask applies to it as a whole.
- A stencil mask is painted in the fill colour even when the fill is a pattern.
- Optional content follows the default configuration only: its usage entries and the other configurations are not read.

In text:

- Symbol and ZapfDingbats, when the file does not embed them, draw nothing; their codes still advance by the widths the
  file states.
- A composite font's CMap is read when the file embeds it or names Identity-H or Identity-V; any other predefined CMap
  (the CJK ones) is read as Identity.
- A code that maps to no glyph draws nothing, where some viewers draw the font's `.notdef` glyph, often a box.
- Vertical metrics come from `DW2`; per-glyph `W2` entries are not read.
- A bare CFF font's encoding may be StandardEncoding or its own; ExpertEncoding and the expert charsets are not read.
- Glyphs are not hinted: edges that fall between pixels are smoothed, not snapped to the grid.

## Edit pages

```csharp
document.ArrangePages([3, 1, 2]);       // a page left out is removed, one named twice appears twice
document.DeletePages([4]);
document.DuplicatePage(1);              // the copy goes right after the page
document.RotatePages(90, [2]);          // clockwise, on top of the page's own turn; null pages = every page
document.CropPages(new PdfRectangle(36, 36, 559, 806));
var inserted = document.InsertPages(2, appendix);           // another PdfDocument's pages, before page 2
var stamped = document.Stamp([new PdfStamp { Text = "Page {page} of {pages}" }]);
```

Page numbers are always the document's numbers as they are now, from 1. Every edit changes the document in memory;
`Pages` and `PageCount` show the result straight away, and nothing reaches a file until it is saved. A page out of
range, an angle that is not a multiple of 90 or a box with no area throws: those are programmer errors.

A page copied by `ArrangePages` or `DuplicatePage` shows the same content without the annotations, which stay with the
original: an annotation belongs to one page, and a form field shown on two would be one field in two places. A page
moved out of a nested page tree keeps what it inherited from its nodes (resources, boxes, rotation).

`InsertPages` writes the document again as one new file holding both, so a document with inserted pages can be saved
only by rewriting (`CanSaveIncrementally` turns false). Edits made to either document before the insert are part of it.

## Stamps

A stamp is text, an image or both, painted on the pages it names (every page when `Pages` is null):

```csharp
document.Stamp([
    new PdfStamp { Text = "Page {page} of {pages}", FontSize = 9 },                       // bottom centre, 36 pt up
    new PdfStamp { Text = "DRAFT", FontSize = 72, Color = PdfColor.Parse("#FF0000"),
                   Opacity = 0.15, Rotation = 45, Anchor = PdfStampAnchor.Center, Underneath = true },
    new PdfStamp { Image = logo, ImageWidth = 80, Anchor = PdfStampAnchor.TopRight, Margin = 24 },
]);
```

- `{page}` and `{pages}` are filled in per page; a line break starts a new line, and a line is never wrapped.
- The anchor and the margin are read in the orientation the page is shown in, so a footer on a page turned 90° sits along
  the edge the reader sees at the bottom.
- `Underneath` draws the stamp before the page's content, as a watermark behind the text; otherwise it goes on top.
- The text is set in the family `FontFamily` names when the machine has it, otherwise in the packaged Noto Sans, which
  draws the same everywhere; a character the font lacks is drawn from Noto Sans. The glyphs used are embedded as a subset.
- A JPEG is embedded as it is; a PNG keeps its transparency.

The page's own content stream is not changed: it is drawn between the stamps that go under it and those that go over it,
wrapped so that no state it leaves behind reaches them. A page stamped before, by this library or another, keeps its
stamps.

## Annotations

```csharp
document.AddAnnotations([
    new PdfAnnotation { Page = 1, Bounds = new PdfRectangle(72, 700, 92, 720), Contents = "Check this figure", Author = "Reviewer" },
    new PdfAnnotation { Page = 1, Bounds = new PdfRectangle(72, 640, 300, 655), Kind = PdfAnnotationKind.Highlight },
    new PdfAnnotation { Page = 2, Bounds = new PdfRectangle(72, 50, 200, 65), Kind = PdfAnnotationKind.Link, Uri = new Uri("https://example.com") },
    new PdfAnnotation { Page = 3, Bounds = new PdfRectangle(72, 50, 200, 65), Kind = PdfAnnotationKind.Link, TargetPage = 1 },
]);

var all = document.ReadAnnotations();                                   // every kind, form widgets included
var removed = document.RemoveAnnotations(a => a.Subtype == "Highlight"); // how many went
```

The kinds added are notes, highlights, rectangles and links, written without appearance streams: viewers draw them from
their dictionaries, as the standard allows. `ReadAnnotations` lists every annotation the pages hold, whoever wrote it,
with its subtype as the file names it, and a link's address or target page; a link to a page keeps pointing at that page
when pages move.

## Forms

```csharp
foreach (var field in document.ReadFields().Value)
    Console.WriteLine($"{field.Name} ({field.Type}) = {field.Value}");   // address.city (Text) = Turin

var filled = document.FillFields(new Dictionary<string, string?>
{
    ["name"] = "Grace Hopper",
    ["country"] = "Spain",   // one of the combo box's choices
    ["agree"] = "Yes",       // a check box: its on-state, or Yes/true/On/1; Off/No/false/0 to clear
    ["payment"] = "cash",    // a radio group: a button's export value or state
    ["amount"] = "1234.5",   // held as given, shown as its format says: € 1,234.50
});
if (filled.TryGetError1(out var field))   // a name the form lacks, a value the field does not offer
    return field.Reason;

document.AddFields([
    new PdfFieldDefinition { Name = "customer", Type = PdfFieldType.Text, Page = 1, Bounds = new PdfRectangle(72, 680, 300, 704) },
    new PdfFieldDefinition { Name = "tier", Type = PdfFieldType.ComboBox, Page = 1, Bounds = new PdfRectangle(72, 640, 200, 664), Options = ["Basic", "Pro"] },
    new PdfFieldDefinition { Name = "size", Type = PdfFieldType.RadioButton, Page = 1, Options = ["S", "M", "L"],
        Buttons = [new(72, 600, 88, 616), new(112, 600, 128, 616), new(152, 600, 168, 616)], Value = "M" },
    new PdfFieldDefinition { Name = "code", Type = PdfFieldType.Text, Page = 1, Bounds = new PdfRectangle(72, 560, 252, 584), MaxLength = 6, Comb = true },
    new PdfFieldDefinition { Name = "signature", Type = PdfFieldType.Signature, Page = 1, Bounds = new PdfRectangle(300, 100, 500, 160) },
]);

byte[] xfdf = document.ExportFieldValues(PdfFieldDataFormat.Xfdf).Value;   // or Fdf
PdfDocument.Open(blankForm).Value.ImportFieldValues(xfdf);                  // filled as FillFields fills

document.FlattenFields();   // the values become page content, and the form goes
```

**Reading** lists the terminal fields of the field tree with their full names (`address.city`), what they inherit from
their parents, and where their first widget is. A field the tree names more than once, even among its own kids, is read
once. A check box or radio group reads as the export value of the button that is on, and lists its buttons' export values
as `Options`. A text field tells its maximum length, whether it is a comb, a password or rich text (with the rich value as
the file holds it), and the format, range and place in the calculation order its Acrobat scripts declare: the scripts are
recognised by their text (`AFNumber_Format`, `AFPercent_Format`, `AFDate_FormatEx`, `AFRange_Validate`), never run.
`Actions` lists what the field and its widgets do on each trigger: a script's text, a link's address, a reset.

**Filling** sets each value and draws every widget of the field again: the text in an embedded font (Noto Sans, or the
family given when the machine has it), at the size the field's default appearance asks for or sized to the box, aligned as
the field says, wrapped at the box's width when the field takes several lines; a list box with its choice highlighted; a
comb with a character in each cell; a password as asterisks. A field with a format holds the value given and shows it
formatted, in red for a negative number when the format asks; a number may use the format's own decimal comma, a date
ISO 8601 or the format's pattern. A check box or radio group is switched to the state named, or to the button exporting the
value. A rich-text field gets a plain rich value in step with the new value. Every value is checked first: a name the form
lacks (`NotFound`), a push button or signature field (`TakesNoValue`), a choice not offered, a state the box lacks, a text
longer than the field's maximum, a number or date the format cannot read, a number outside the range
(`ValueNotAllowed`) returns a `PdfFieldError` and changes no field. A read-only field is filled: the flag is for the person
in the viewer, not for the document's author. Calculated fields are filled only when a `PdfFieldCalculator` is passed: it
is called for each in the form's calculation order, with the values so far, and its results are checked like the rest.
The library never runs a form's JavaScript, so a format written another way (`AFDate_Format` by index, `AFTime_*`,
`AFSpecial_*`, a script of the form's own) is not recognised and the value is shown as given; rich text is drawn as its
plain value, without the styling.

**Adding** creates the form when the document has none and adds text, check box, radio group, combo box, list box, push
button and signature fields, each with an appearance of its first value; a signature field is left empty for a signer. A
radio group is one field with a widget for each box in `Buttons`, whose export values are its `Options`; a text field can
be a comb (a maximum length is then required), a password or rich text. A name the form already holds returns
`PdfFieldError` with `AlreadyExists`; definitions a caller got wrong (two fields of one name, a page the document lacks, a
choice field without options, a radio group without a box for each export value) throw. The text a person types in a
viewer is set in Helvetica, which the form names as `/Helv` as viewers expect.

**Exporting and importing** values write the form as FDF or XFDF, the fields nested as the tree nests them, a button as
the state that is on. Import reads either format, nested or with dotted full names, and fills as `FillFields` does:
malformed data (a DTD included) returns `MalformedData`, an unknown name `NotFound`. Annotations in an FDF file are not
read.

**XFA**: `ReadXfa` tells whether the document has an XFA form, whether it is dynamic (`/NeedsRendering`) and whether
AcroForm fields stand behind it, and returns its packet names and its data. The XFA form is never laid out: a static
one is filled through its AcroForm fields, and `RemoveXfa` drops the XFA so viewers show those fields and the values
just filled rather than the XFA data. A dynamic form has no fields to fill.

**Flattening** paints each visible widget's appearance into its page where the widget was, drops hidden ones, and removes
the widgets and the form. The page's own content is wrapped so that no state it leaves behind moves the fields.

## Redaction

```csharp
var areas = document.FindRedactions(new PdfRedactionSearch { Preset = PdfRedactionPattern.Iban }).Value;
document.MarkRedactions([
    .. areas,
    new PdfRedactionArea(1, new PdfRectangle(72, 600, 300, 640)) { OverlayText = "Removed" },
]);

var applied = document.ApplyRedactions(new PdfRedactionOptions { RemoveMetadata = true, RemoveJavaScript = true });
if (applied.TryGetError(out var error))
    return string.Join("\n", error.Leftovers);   // what the read-back check still found under an area
var bytes = document.Save().Value;
```

Redaction takes content out of the file, not out of view: a black box drawn over text leaves the text for any reader to
copy. It goes in three steps.

**Finding** reads each page's text as extraction does, line by line, and gives an area for every match: of text as it is
(`Text`, optionally ignoring case), of a regular expression (`Pattern`), or of a preset. `Email` finds addresses; `Iban`
finds IBANs, written compact or in groups of four, and accepts one only when its check digits are right (ISO 7064 mod
97-10); `ItalianFiscalCode` finds codici fiscali and accepts one only when its check letter is right. An area is the box
around the characters matched, in the page's default user space, before `/Rotate`. A match does not run across lines.

**Marking** writes each area as a redaction annotation (`/Redact`), which viewers show and other tools can apply. Marks
another tool made are applied the same way, each quadrilateral an area.

**Applying** removes what lies under the marks:

- a glyph an area covers more than a fifth of (so a neighbour that kerning pushes slightly under it stays), with the
  replacement text and alternate descriptions that marked content and the structure tree give for it; the text after it
  keeps its place;
- the pixels of an image under an area, overwritten with the area's fill (white without one) and the image written
  again: a JPEG stays a JPEG, anything else is written as RGB samples, with a soft mask where it has transparency; inline
  images too; an image whose samples cannot be decoded goes whole;
- a subpath wholly inside an area; a path crossing an area's edge is painted through a clip that leaves the areas out,
  and so is a shading; a clipping path stays, since what it hides would show without it;
- annotations over an area, form fields' widgets included, with a field's value when its last widget goes, the
  annotations that point at a removed one, and an XFA form, whose data would keep every value.

A form XObject that changes is copied for the page being redacted, so a page that draws it too keeps it as it was. Each
area is then filled with its colour, and given its `OverlayText` in Helvetica, upright as the page is shown. The document
is written again as a new file, holding only what it reaches, so no earlier revision survives; then it is read back and
checked with the same rule: anything still under an area returns a `PdfRedactionError` listing it, and the document is
left as it was. After a redaction `CanSaveIncrementally` is false. An encrypted document is written without its
encryption, which needs `CanRemoveEncryption`; give `PdfSaveOptions.Encryption` to `Save` to encrypt it again.

`PdfRedactionOptions` removes more on request: the document information, XMP metadata and pages' private data
(`RemoveMetadata`); document-level JavaScript and every JavaScript action (`RemoveJavaScript`); embedded files and file
attachment annotations (`RemoveAttachments`); the content and annotations of layers hidden when the document opens
(`RemoveHiddenLayers`).

What applying does not look inside: the cells of tiling patterns and the glyph procedures of Type 3 fonts (the glyphs
themselves are removed like any other); a subpath that starts without a move of its own is kept, since it needs the
point the one before ends at. A text field's value stays when the field keeps a widget outside the areas.

## Signatures

```csharp
using var certificate = X509CertificateLoader.LoadPkcs12FromFile("signer.pfx", password);
var signed = document.Sign(certificate, new PdfSignatureOptions
{
    Bounds = new PdfRectangle(320, 72, 540, 120),   // null: an invisible signature
    Reason = "Approved",
    Location = "Milan",
    Timestamp = new HttpTimestampAuthority(new Uri("https://tsa.example.com")),
});
if (signed.TryGetError1(out var refused))   // the field is signed already, is not a signature field, the authority failed
    return refused.Reason;
byte[] file = document.SaveIncremental().Value;   // the signed file

foreach (var signature in document.ReadSignatures().Value)
    Console.WriteLine($"{signature.FieldName}: {signature.IsValid} {signature.CoversWholeDocument} {signature.Problem}");
```

**Signing** appends an update with the signature after the document as it stands, its unsaved edits included, and the
document then is the signed file: a later edit or a second signature goes after it, and every earlier signature stays
valid. The signature is a detached CMS over the whole file but its own value (PAdES `ETSI.CAdES.detached` by default,
`adbe.pkcs7.detached` with `Format = Pkcs7`), SHA-256 with the certificate's RSA or ECDSA key; `Chain` adds the
intermediate certificates. It fills an empty signature field of that name, or adds one on `Page`: visible with the
signer, the time and the reason drawn in `Bounds` (`AppearanceText` to say something else), invisible without. A
`Timestamp` authority puts an RFC 3161 token over the signature value into it; `TimestampRoom` is the space kept for that
token, and a token larger than it is refused rather than truncated. `MeasureTimestampRoom = true` asks the authority for
one token first and keeps that token's size instead: one request more, and room for an authority whose tokens are large.
`AppearanceImage` (a PNG or a JPEG) puts an image at the left of a visible signature, with the text beside it, or alone
in the box when `AppearanceText` is empty. An encrypted file is signed under its key. A field
signed already (`AlreadySigned`), a field of another type (`NotASignatureField`), and an authority that does not answer,
refuses, or answers for other bytes (`TimestampFailed`) return a `PdfSignatureError` and leave the document as it was. A
certificate without a private key, a page the document lacks, and a repaired file (see `SaveIncremental` below) throw.

**A key the process does not hold.** An HSM, a smart card or a key vault that signs a hash when asked is an
`IPdfSignatureProvider`: its `Certificate`, and `SignHash`, given the 32 bytes of a SHA-256. `document.Sign(provider,
options)` asks it once. `samples/Pragmatic.Documents.Pdf.Pkcs11.Samples` is one over PKCS#11 (with Pkcs11Interop, which
no Pragmatic package references): it logs in to a token, finds the key and the certificate by label, and signs with the
key where it is; `Pragmatic.Documents.Pdf.Conformance.Tests` runs it against SoftHSM in a container. A service that
answers later takes two steps:

```csharp
var prepared = document.PrepareSignature(signerCertificate, options).Value;   // the public certificate is enough
byte[] value = await service.SignHashAsync(prepared.HashToSign);              // RSA PKCS#1 v1.5, or ECDSA (DER or r ‖ s)
var embedded = document.EmbedSignature(prepared, value);                       // checked, time-stamped if asked, written

// Or a service that builds the whole CMS itself over the document's digest:
byte[] cms = await service.SignDigestAsync(prepared.DocumentDigest);
var embeddedCms = document.EmbedCms(prepared, cms);                            // checked over the covered bytes, written as it came
```

`PrepareSignature` writes the field and the room and hands out `HashToSign` (the SHA-256 of the signed attributes, which
carry the document's digest) and `DocumentDigest` (the SHA-256 of the bytes the signature covers). Edits made before it
are part of what is signed; an edit made after it makes `EmbedSignature` and `EmbedCms` throw, since the hash is no longer
the document's. Every value is checked with the certificate's public key, and every CMS over the covered bytes, before
anything is written: one that does not verify returns `SignatureInvalid`, a CMS larger than `prepared.Room` returns
`SignatureTooLarge`, and the document is left as it was, the prepared signature still waiting for a right answer. A CMS
from a service is written as it came: its unsigned attributes, such as a time-stamp it added, stay, and the options'
`Timestamp` is not asked.

**Certifying and locking.** `Certification` makes the signature the document's certification (DocMDP), at one of three
levels: `NoChanges`, `FormFilling` (filling in the form and signing it) or `FormFillingAndAnnotations` (annotations as
well). A document has one certification and it must be its first signature: certifying a document certified or signed
already returns `CertificationRefused`, and signing one certified with `NoChanges` returns `ChangesNotPermitted`.
`FieldLock` locks fields with the signature (FieldMDP): `PdfFieldLock.All`, `PdfFieldLock.Only("total", "iban")` or
`PdfFieldLock.AllExcept("notes")`, written on a new field as its `/Lock` and in the signature; a field that already has a
`/Lock` is signed under it when `FieldLock` is null. Neither stops an edit made through this library or another one: they
say what a later change is allowed to be, and verification judges it.

```csharp
document.Sign(author, new PdfSignatureOptions { FieldName = "author", Certification = PdfCertification.FormFilling });

foreach (var change in document.ReadSignatures().Value[0].Changes)
    Console.WriteLine($"{change.Kind} {change.Subject}: {(change.Permitted ? "permitted" : "forbidden")}");
// FieldFilled city: permitted
// PageAdded page 3: forbidden
```

**Verifying** reads every signed field of the file as opened or last signed: `DigestMatches` says the covered bytes are
those signed, `SignatureValid` that the signer's key made the signature, `CoversWholeDocument` that nothing was appended
after it (false for every signature but the last when a file was signed several times), `Timestamp` what the token says
and whether it covers this signature. SHA-1, SHA-256, SHA-384 and SHA-512 with RSA or ECDSA are read, with or without
signed attributes. A byte range that does not fit the file or a value that is not a CMS is a `Problem` on that signature,
not an error. `Certification` and `FieldLock` are what the signature states. `Changes` lists what changed after a
signature that does not cover the whole file, found by comparing the revision it signed with the file as it is: a field
filled, removed or added, a signature added, an annotation added, changed or removed, a page added, removed or changed,
anything else in the catalog. Each is `Permitted` or not by the certification the signed revision carries and the fields
the signature locks, and `ChangesPermitted` says whether all of them are; without either, every change is permitted and
still listed. A byte range that ends inside an update, where no revision can be read, is one forbidden change.

**Trusting the signer.** `ReadSignatures(trust)` also judges each signer, in `Trust`. The roots, any intermediates the
signature does not carry, and the revocation data come from the options and from the file's validation data (its DSS,
see below). Nothing is fetched unless the options name a `RevocationSource`.

```csharp
var signatures = document.ReadSignatures(new PdfTrustOptions
{
    TrustedRoots = [companyRoot],              // empty: the machine's trusted roots
    Intermediates = [issuingCa],               // besides the certificates the signature carries
    Crls = [crlBytes],                         // DER revocation lists
    OcspResponses = [ocspBytes],               // DER OCSP responses
}).Value;
var trust = signatures[0].Trust!;
Console.WriteLine($"{trust.IsTrusted} {trust.Revocation} at {trust.ValidationTime} {trust.Problem}");
```

The time a signature is judged at is the time-stamp's when its token is valid and its authority chains to a trusted
root (`TimeFromTimestamp`), so a signer whose certificate expired or was revoked after it signed stays trusted; otherwise
it is now (`Now` to choose it). `ChainTrusted` says the signer's certificate chains to a trusted root with every
certificate valid at that time; `Chain` is the chain. `Revocation` is `Revoked` when a certificate of the chain was revoked
at or before that time, `Good` when each certificate but the root has revocation data from its issuer that speaks for that
time, and `Unknown` otherwise. Revocation data speaks for a time when it was issued at or after it, or when its validity
period (up to its next update) covers it. A list counts when its issuer signed it; an OCSP response counts when the issuer
signed it, or a responder the issuer certified for OCSP signing. Data that does not decode, is signed by anybody else, or
names another certificate is ignored. `RevokedAt` and `RevokedCertificate` report a revocation even when it came after the
validation time and leaves the signature good. `IsTrusted` needs both a trusted chain and `Good`. Indirect revocation
lists and delegated list signers are not read.

With `RevocationSource`, a certificate of a trusted chain that nothing given speaks for gets its revocation data fetched:
from the OCSP responder its certificate names, then from its CRL distribution points. `new HttpRevocationSource()` does it
over HTTP (an `HttpClient` of yours, and a timeout, 10 seconds by default); a source of your own implements
`IPdfRevocationSource`. What one signature fetched serves the later signatures of the same call.

## Long-term validation (PAdES B-LT and B-LTA)

A signature verifies as long as its signer's certificate and the revocation data for it can be found. Both expire:
certificates run out, responders go away. A long-term signature carries them inside the file.

```csharp
document.Sign(signer, new PdfSignatureOptions { Timestamp = tsa });            // B-T: signed and time-stamped

document.AddValidationData(new PdfValidationDataOptions                       // B-LT: what verifying it needs, stored
{
    Certificates = [companyRoot],                                             // besides what the signature carries
    Crls = [crlBytes], OcspResponses = [ocspBytes],                           // given, or ...
    Source = new HttpRevocationSource(),                                      // ... fetched for what is missing
}).Value;

document.AddDocumentTimestamp(tsa).Value;                                     // B-LTA: a token over all of it
document.AddValidationData(new PdfValidationDataOptions { Certificates = [tsaRoot], Source = source }).Value;
byte[] archived = document.SaveIncremental().Value;
```

`AddValidationData` builds, for every signature and document time-stamp in the file, the chain of its signer and of its
time-stamp's authority, from the certificates the signature carries and those the options give, up to a self-signed
root. It then stores, for each certificate but the root, revocation data from its issuer: the lists and responses given
first, and what `Source` fetches when nothing given speaks for it. Everything goes into the catalog's DSS (ISO 32000-2
§12.8.4.3), with a VRI entry for each signature naming its own data, in an incremental update. Every signature stays
valid and every certification level permits the update. What the DSS held already is kept. A chain that misses an issuer,
or a certificate left without revocation data, returns `ValidationDataMissing` with the certificate's subject, and the
document is left as it was.

`AddDocumentTimestamp` adds an invisible field whose value is an RFC 3161 token over the whole file as it stands
(`/SubFilter /ETSI.RFC3161`, `/Type /DocTimeStamp`). It is named `DocumentTimestamp1`, `DocumentTimestamp2`… or
`FieldName`, and has `TimestampRoom` and `MeasureTimestampRoom` as signing has. It proves that the file, validation data
included, existed at that time. Before the last authority's certificate expires, `AddValidationData` for that authority
and a new `AddDocumentTimestamp` extend the proof again. Every certification level permits a document time-stamp. Reading
it back, the time-stamp is a signature with `IsDocumentTimestamp`, its authority as `Signer` and its time as `Timestamp`.
A signature made before it lists it as a `TimestampAdded` change, permitted.

pyHanko, at a pinned version and with no network, checks what these methods write. It validates a B-LT file with
revocation required from its DSS alone. A B-LTA file passes its ETSI EN 319 102-1 long-term validation, with the document
time-stamp as the evidence record. A signature made in two steps verifies there as it does here.

## Encryption

```csharp
document.Save(stream, new PdfSaveOptions
{
    Encryption = new PdfEncryption { OwnerPassword = owner, UserPassword = "", Permissions = PdfPermissions.Print | PdfPermissions.CopyContent },
});
PdfPermissions allowed = document.Permissions;   // what an opened file's /P allows; All when it is not encrypted
```

`Encryption` writes the new file under AES-256 (revision 6), opened by the user password (empty: anyone, with the
permissions given) or the owner's. The permissions are what a viewer is asked to honour; they are not enforced by the
cipher. A file encrypted with RC4, AES-128 or AES-256 opens with its password, and `SaveIncremental` keeps it under its
own key. `Pragmatic.Documents.Pdf` takes the same `PdfEncryption` in `PdfRenderOptions.Encryption`.

`PdfEncryption` also chooses:

- **`Algorithm`**: `Aes256` (the default), or `Aes128` (revision 4) and `Rc4` (revision 3, 128 bit) for a reader that
  predates PDF 2.0. RC4 is broken as a cipher; it is there for the readers that need it, not as a choice. The older
  revisions take passwords of Latin-1 characters only, and refuse any other.
- **`EncryptMetadata = false`**: the XMP metadata stream stays in the clear, so a search index reads it, while everything
  else is encrypted. Not with RC4, which has no crypt filters to say so.
- **`EmbeddedFilesOnly`**: only the attachments are encrypted; the pages and metadata open without a password. Not
  with RC4.

An AES-256 password is prepared with SASLprep, and one SASLprep refuses (a control character, a private-use or
non-character code point, a mix of directions) is refused with `ArgumentException`.

### Encrypting for certificates

```csharp
document.Save(stream, new PdfSaveOptions
{
    CertificateEncryption = new PdfCertificateEncryption
    {
        Recipients =
        [
            new PdfEncryptionRecipient { Certificate = legal },                                    // every permission
            new PdfEncryptionRecipient { Certificate = auditor, Permissions = PdfPermissions.Print },
        ],
    },
});
var opened = PdfDocument.Open(bytes, new PdfOpenOptions { Certificate = legalWithKey });
```

`CertificateEncryption` writes the public-key handler (`adbe.pkcs7.s5`, AES-256 or AES-128): no password, and each
recipient opens the file with the private key of its certificate, with the permissions given to it. Each recipient gets
its own CMS envelope, RSA key transport with PKCS#1 v1.5, as Acrobat and pyHanko write it. Recipients must have RSA keys;
an elliptic-curve certificate is refused. A file written this way records no ISO 32004 MAC, and the MAC of a file that
has one is not checked when it is read. The renderer in `Pragmatic.Documents.Pdf` encrypts with passwords only.

### Removing encryption

`Save` with `RemoveEncryption` writes the document without its encryption, the same pages, text and fields. Since that
copy grants every permission, it is allowed only when `document.CanRemoveEncryption` is true: the file was opened with
its owner password, or its permissions already grant everything (for a certificate, those of the recipient who opened
it). The same holds for writing it under a new key with `Encryption` or `CertificateEncryption`. Otherwise `Save`
throws `InvalidOperationException`; `SaveIncremental` still keeps the file under its own key.

pyHanko and PyMuPDF, at pinned versions, check what these options write. A file encrypted here for a certificate opens
in pyHanko with the recipient's key, with that recipient's permissions, and one pyHanko encrypts opens here. AES-128,
RC4 and AES-256 files open in MuPDF with the permissions they were given. MuPDF has no public-key handler, so it opens no
certificate-encrypted file, ours or pyHanko's. A password prepared with SASLprep opens in pyHanko.

## Attachments

```csharp
document.AddAttachments(
[
    new PdfAttachment
    {
        FileName = "factur-x.xml",
        Content = invoiceXml,
        MimeType = "text/xml",
        Description = "Invoice data",
        Relationship = PdfAttachmentRelationship.Data,   // the /AFRelationship PDF/A-3 asks for
    },
]);
IReadOnlyList<PdfAttachment> files = document.ReadAttachments().Value;   // name order, content decoded
```

An attachment is an embedded file listed in the catalog's name tree under its file name and associated with the document
(`/AF`), with its MIME type, size, MD5 checksum and modification date (the file's own, or `now`). The files already
embedded stay; one added under a name already taken replaces it in the list. An encrypted document embeds the files under
its own key, and `SaveIncremental` keeps the original bytes as they were. Reading follows a name tree of any shape in
bounded time: a node listed twice, or listing itself, is read once.

## Archival files (PDF/A)

Renders conform to PDF/A through `PdfRenderOptions.Conformance` in `Pragmatic.Documents.Pdf`, with the files to embed in
`PdfRenderOptions.Attachments`:

```csharp
var pdf = PdfRenderer.Render(model, options: new PdfRenderOptions
{
    Conformance = PdfConformance.PdfA3b,
    Attachments = [new PdfAttachment { FileName = "invoice.xml", Content = xml, MimeType = "text/xml", Relationship = PdfAttachmentRelationship.Data }],
});
```

`PdfA2b` and `PdfA3b` add an output intent with an sRGB ICC profile, the `pdfaid` schema in the XMP packet (which
already repeats the document information), a CIDSet in every font subset, and printable annotations; every font is
embedded either way. PDF/A-3 is PDF/A-2 with embedded files. The levels `u` (`PdfA2u`, `PdfA3u`: text that maps to
Unicode) and `a` (`PdfA2a`, `PdfA3a`: a tagged, accessible file) claim more of the same file, since every render is
tagged and maps its text to Unicode ([Tagged structure](/modules/documents/pdf-rendering/#tagged-structure)). What a profile forbids fails
the render with a `PdfRenderException` before anything is written: a CMYK image or colour (the output intent is sRGB),
an encryption, and attachments under PDF/A-2.

`PdfA1b` (ISO 19005-1) is written as PDF 1.4, with no object streams, and refuses transparency: a translucent watermark
or an image with an alpha channel fails the render, and so does an attachment. `PdfA4` (ISO 19005-4) is PDF 2.0: the
XMP names the revision (`pdfaid:rev`) in place of a level, and the information dictionary, which PDF 2.0 deprecates, is
left out; attachments are allowed, as under PDF/A-3.

veraPDF validates a sample rendered at `PdfA1b`, `PdfA2b` and `PdfA4`, and the invoice below at `PdfA3b`, in
`Pragmatic.Documents.Pdf.Conformance.Tests`.

### Factur-X and ZUGFeRD invoices

A Factur-X (or ZUGFeRD, or XRechnung) invoice is a PDF/A-3 file with the invoice's Cross Industry Invoice XML embedded.
`PdfRenderOptions.FacturX` embeds it, under the name the standard gives (`factur-x.xml`, `xrechnung.xml` for XRechnung),
with the relationship the profile asks for (`Data` for MINIMUM and BASIC WL, `Alternative` otherwise), and declares it
in the `fx` XMP schema with the extension schema PDF/A needs to accept it:

```csharp
var pdf = PdfRenderer.Render(model, options: new PdfRenderOptions
{
    Conformance = PdfConformance.PdfA3b,
    FacturX = new PdfFacturX { Xml = ciiXml, Profile = PdfFacturXProfile.EN16931 },
});
```

The XML is the caller's: the renderer embeds it, it does not write CII. It reads the guideline identifier the XML
declares (`ExchangedDocumentContext/GuidelineSpecifiedDocumentContextParameter/ID`) and refuses a profile that is not
that one, XML that is not well formed, and a conformance other than PDF/A-3. Mustang, the open Factur-X validator,
passes an EN 16931 invoice rendered here, and rejects the same invoice with totals that do not add up.

### Print files (PDF/X-4)

`PdfX4` writes for a press (ISO 15930-7): PDF 1.6, the press's CMYK ICC profile as a `GTS_PDFX` output intent, a
`TrimBox` on every page (with the bleed, a `BleedBox` and `MediaBox` wider by `DocumentModel.Bleed`), the `pdfxid`
schema, the trapping state and the document identifiers in XMP. RGB is written against an embedded sRGB ICC profile,
not as DeviceRGB, and a neutral grey goes to the black ink alone; CMYK and spot colours
([Styles](/modules/documents/pdf-rendering/#styles-and-fonts)) go as they are.

```csharp
var pdf = PdfRenderer.Render(model, options: new PdfRenderOptions
{
    Conformance = PdfConformance.PdfX4,
    OutputIntent = new PdfOutputIntent { Profile = File.ReadAllBytes("press.icc"), Identifier = "FOGRA39" },
});
```

The render fails without a title, without the output intent or with one that is not a CMYK output profile, and with
an encryption or attachments. No open validator checks PDF/X (veraPDF validates PDF/A and PDF/UA only), so the tests
check what the file's structure shows against the standard, and read the boxes, the output intent and the `Separation`
of a spot colour back with MuPDF, which draws the spot through its alternate.

### Converting an existing file to PDF/A-2b

A file opened with `PdfDocument` can be written again as PDF/A-2b, as far as a conversion can take it:

```csharp
var report = document.ConvertToPdfA2b().Value;
if (report.Converted)
    File.WriteAllBytes("archived.pdf", report.File!);
else
    foreach (var reason in report.Blocked)
        Console.WriteLine(reason);   // "The font 'Symbol' (object 12, first on page 1) is a symbolic font the file does not embed: …"
```

What it changes is listed in `report.Changed`: a standard font the file does not embed gets the metric-compatible
Liberation face embedded in its place (whole, as a TrueType font with its encoding kept), an output intent is added
(sRGB, or `PdfArchiveOptions.OutputIntent` for a file that paints in CMYK), the XMP identifies the file and the
information dictionary is brought in line with it, scripts and the actions PDF/A forbids are removed, and annotations
are set to print. An encryption is removed when the file was opened with its owner password, or grants every
permission.

What it cannot fix is named in `report.Blocked`, and then no file is written: an encryption that withholds permissions,
a symbolic or composite font the file does not embed, a device colour the output intent cannot read, an annotation of a
kind PDF/A forbids or with no appearance, an embedded file, a stream compressed with LZW. veraPDF passes a converted
file in the conformance suite. The conversion targets PDF/A-2b only: it does not flatten transparency for PDF/A-1b.

## Save

```csharp
byte[] signedStillValid = document.SaveIncremental().Value;   // the original bytes, then the edits
byte[] compact = document.Save().Value;                       // a new file of what the document reaches
document.Save(stream, new PdfSaveOptions { StripMetadata = true });
```

- **`SaveIncremental`** appends one update after the original bytes, which stay as they were: a signature over them
  stays valid, and an encrypted file stays encrypted under its key. It is refused (`InvalidOperationException`) for a
  repaired file, whose damaged cross-reference data an update cannot follow, and once pages of another document were
  inserted.
- **`Save`** writes a new file: earlier updates collapsed, objects nothing points at left out (replaced pages, removed
  annotations), uncompressed streams compressed (`RecompressStreams`), identical streams written once
  (`DeduplicateStreams`), metadata left out on request (`StripMetadata`). A signature does not survive, since what it
  signed were the old bytes. An encrypted document is written again only when told how: under a new key with
  `Encryption` or `CertificateEncryption`, or plain with `RemoveEncryption`, and only when `CanRemoveEncryption`
  allows it; otherwise `Save` throws.

## When a part of the file does not read

Opening reads the cross-reference data and the page tree; the rest of the file (content, resources, annotations) is read
when an operation reaches it. A part damaged past repair, or one that goes past a limit, surfaces then: the operations
that read the file (`Stamp`, `InsertPages`, the annotation and form methods, extraction, the saves) return a
`PdfReadError` instead of throwing, with `Code` `PDF_DAMAGED` or `PDF_LIMIT_EXCEEDED` and the limit in `Limit`. An
operation that fails leaves the document as it was. The page edits (`ArrangePages`, `DeletePages`, `DuplicatePage`,
`RotatePages`, `CropPages`) read only what opening read, so they cannot fail this way.
