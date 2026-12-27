---
title: "Existing PDF Files"
description: "The `Pragmatic.Pdf` package works on PDF files that already exist: a contract a customer uploads, an invoice another"
editUrl: https://github.com/pragmatic-design/Pragmatic.Design/edit/main/Pragmatic.Documents/docs/pdf-files.md
sidebar:
  order: 7
---
The `Pragmatic.Pdf` package works on PDF files that already exist: a contract a customer uploads, an invoice another
system wrote. `PdfDocument` opens one and tells you what it holds. It is managed .NET, with no native library, and it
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
}
```

What opening does:

- **Damaged files are repaired**, as readers do: when the cross-reference data is missing or points at the wrong
  offsets, the file is scanned for its objects and the table rebuilt. `WasRepaired` says so; the document is then what
  a reader shows, which may not be all the writer meant.
- **Encrypted files are decrypted** with the standard security handler: RC4 (40 and 128 bit), AES-128 and AES-256. A
  file encrypted only to carry permissions, with an empty user password, opens without one; otherwise pass the user or
  the owner password in `PdfOpenOptions.Password`.
- **Pages carry what they inherit** from the page tree. `MediaBox` is US Letter when the file names none; `CropBox` is
  the media box when the file names none, and is clipped to it; `Rotation` is 0, 90, 180 or 270.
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
| `UnsupportedSecurity` | `PDF_UNSUPPORTED_SECURITY` | Encrypted by a handler other than the standard one (a certificate, a plug-in) |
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
| `MaxDecodedLength` | 512 MiB | What one stream decodes to: checked while it decodes, so a decompression bomb stops before its output is allocated |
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
cut short, a chunk removed, a run overwritten) that each open or are refused, within five seconds. The fuzz harness in
`fuzz/Pragmatic.Documents.Fuzz` runs the same open under coverage guidance (`pdf-open`).
