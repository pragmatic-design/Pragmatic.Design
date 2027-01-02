---
title: "Pragmatic.Documents"
description: "Document, email, spreadsheet, templating, and export tooling for Pragmatic.Design: render a single"
editUrl: https://github.com/pragmatic-design/Pragmatic.Design/edit/main/Pragmatic.Documents/README.md
sidebar:
  order: 0
  label: Overview
---
Document, email, spreadsheet, templating, and export tooling for Pragmatic.Design: render a single
document model to PDF, DOCX, HTML email, CSV, and XLSX.

`Pragmatic.Documents` is an umbrella module: a JSON-serializable document model plus renderers,
template resolvers, markup parsers, and data-source integrations. You build a `DocumentModel` (directly
or from markup/templates) and render it to whichever format you need: the model is the single source.

## Package map

| Package | Purpose |
|---------|---------|
| **Models** | |
| `Pragmatic.Documents.Model` | Page-oriented document model (`DocumentModel`, `DocumentBuilder`) |
| `Pragmatic.Email.Model` | HTML email model |
| `Pragmatic.Documents.Spreadsheet` | Spreadsheet model for XLSX/CSV |
| **Renderers and I/O** | |
| `Pragmatic.Documents.Pdf` | `DocumentModel` → PDF, laid out and written in managed code, tagged for screen readers; PDF/A-1b, 2 and 3 (levels b, u, a) and 4, Factur-X invoices, PDF/X-4 with CMYK and spot colours, and PDF/UA-1 |
| `Pragmatic.Pdf` | Existing PDF files: `PdfDocument` opens one from bytes or a stream, with a password, repairing damage, within limits that bound what a hostile file costs; its pages and metadata; text extracted with each character's position, words, lines and a column reading order, images converted to PNG, the fonts listed with their programs, the structure tree of a tagged file read with each element's text; pages arranged, inserted, turned and cropped, stamps and annotations, form fields read, filled (formats, radio groups, combs, calculated values), added, exported and imported as FDF or XFDF and flattened, an XFA form read and removed, signed (PAdES or PKCS#7, RSA or ECDSA, RFC 3161 time-stamps, with a key held elsewhere through a provider or in two steps, certifying the document or locking fields) and verified with the changes made after each signature judged and the signer's chain and revocation checked, kept verifiable for the long term (PAdES B-LT validation data, B-LTA document time-stamps, revocation fetched over HTTP when asked), files embedded and read back, saved incrementally or rewritten, encrypted with passwords (AES-256, AES-128, RC4) or for certificates and decrypted, converted to PDF/A-2b with a report of what was changed and what blocked it; the PDF/A conformance and attachments `Pragmatic.Documents.Pdf` renders with |
| `Pragmatic.Documents.Docx` | `DocumentModel` → DOCX |
| `Pragmatic.Documents.Email` | `EmailModel` → table-based HTML email with inline CSS (`EmailHtmlRenderer`), and its plain-text part (`EmailTextRenderer`) |
| `Pragmatic.Documents.Csv` / `.Xlsx` | Read/write CSV / XLSX |
| `Pragmatic.Documents.Csv.Generator` | Source generator: typed, AOT-safe CSV reader/writer for `[CsvSerializable]` types |
| `Pragmatic.Documents.Ooxml` | OOXML parts (namespaces, relationships, theme, core properties) used by the XLSX writer |
| **Templates** | |
| `Pragmatic.Documents.Markup` | PDX templates end to end: `IPdxTemplates` (a template by name, in the reader's language → document model, or mail subject/HTML/text), template sources, the PDX-Doc / PDX-Email parsers |
| `Pragmatic.Documents.Templating` | Expression engine: parser, evaluator, pipes, data context |
| `Pragmatic.Documents.Templating.I18N` | Date, currency, percent and `t:` pipes over `IStringLocalizer` |
| `Pragmatic.Documents.Templating.Spreadsheet` | XLSX and CSV files as template data sources |
| `Pragmatic.Documents.Templates` / `Pragmatic.Email.Templates` | Template types and resolvers → `DocumentModel` / `EmailModel` |

Add only the packages you need; each renderer depends on its model, not on the others.

`Pragmatic.Documents.Templates` ships for net10.0 and net11.0, with the same API on both. An application on .NET 11 gets the
net11.0 asset, which is compiled with runtime async and resolves a template 21–34% faster.

## Quick Start

A document is a template and its data. The template is a file, changed, translated and reviewed
without a build, shipped inside the module that owns it:

```xml
<!-- templates/invoice.pdxdoc -->
<document title="{{ t:invoice.title }} {{ invoice.number }}">
  <page>
    <heading level="1">{{ t:invoice.title }} {{ invoice.number }}</heading>
    <text>{{ t:invoice.due }}: {{ invoice.total | currency }}</text>
  </page>
</document>
```

```xml
<!-- the module's .csproj -->
<EmbeddedResource Include="templates\*.pdxdoc;templates\*.pdxemail" />
```

```csharp
using Pragmatic.Documents.Markup;
using Pragmatic.Documents.Pdf;
using Pragmatic.Documents.Templating.Data;

// once, in the module: every host that includes it registers the source
[assembly: PdxTemplates<BillingModule>]
// (a hand-built host, or another source: services.AddPdxTemplates(t => t.FromAssemblyOf<BillingModule>()))

// where the document is wanted: IPdxTemplates is injected
var data = new TemplateDataContext()
    .AddSource("invoice", new Dictionary<string, object?> { ["number"] = "INV-001", ["total"] = invoice.Total });

var document = await templates.DocumentAsync("invoice.pdxdoc", customer.Language, data, ct);
byte[] pdf = PdfRenderer.Render(document.Model);   // → PDF
// document.Warnings lists every name the template used and the data did not provide

var mail = await templates.EmailAsync("reminder.pdxemail", customer.Language, data, ct);
// mail.Subject, mail.Html, mail.Text: both bodies from one model
```

The language is the **reader's**, and it governs the `t:` translations and the `date` / `currency` /
`percent` pipes alike. Use `DocumentBuilder` / `EmailBuilder` when code decides the layout, or for what
the markup cannot express (styling other than pagination, hyperlinks); see
[Templating](/modules/documents/templating/), [Markup](/modules/documents/markup-parser/) and
[Getting Started](/modules/documents/getting-started/).

**PDF platforms and fonts.** `Pragmatic.Documents.Pdf` renders in managed code on every platform .NET
runs on. It takes fonts from `PdfRenderOptions.CustomFonts`, then from the machine that renders (read
from its font directories, without fontconfig), then from the Noto Sans it packages, so a container
with no fonts still renders. Merge, split and page count are managed too: the package carries no native
library. See [Platform support](/modules/documents/pdf-rendering/#platform-support) and
[Styles and fonts](/modules/documents/pdf-rendering/#styles-and-fonts).

**A PDF that already exists.** `Pragmatic.Pdf` opens a file, rendered here or written elsewhere, and works on it. Every
failure a caller can act on is a value:

```csharp
using Pragmatic.Pdf;

var opened = PdfDocument.Open(uploaded, new PdfOpenOptions { Password = password });
if (!opened.TryGetValue(out var contract))
    return opened.Error.Failure;                 // PasswordRequired, WrongPassword, Damaged, LimitExceeded

string text = contract.ExtractText().Value;      // in content order, page by page
contract.FillFields(new Dictionary<string, string?> { ["name"] = "Ada Lovelace", ["agree"] = "Yes" });
contract.AddAttachments([new PdfAttachment { FileName = "terms.txt", Content = terms, MimeType = "text/plain" }]);
contract.Sign(certificate, new PdfSignatureOptions { Bounds = new PdfRectangle(72, 72, 300, 120), Reason = "Accepted" });
byte[] signed = contract.SaveIncremental().Value;  // the original bytes, then the edits and the signature
```

Pages, stamps, annotations, extraction, forms, signatures, encryption, attachments and PDF/A each have their section in
[Existing PDF files](/modules/documents/pdf-files/); the sample `SignedInvoiceSample` runs the whole path on a rendered invoice.

## Status

**Functional** within 1.0.0-alpha: PDF, DOCX, HTML email, CSV, and XLSX rendering. Parsing is currently
in-memory; see the [roadmap](https://github.com/pragmatic-design/Pragmatic.Design/blob/main/docs/ROADMAP.md) for streaming and large files.

| [Concepts](/modules/documents/concepts/) | The model-first architecture, choosing a package |
| [Getting Started](/modules/documents/getting-started/) | Build a model and render it |
| [Templating](/modules/documents/templating/) | Template resolvers and data binding |
| [Markup Parser](/modules/documents/markup-parser/) | Building a model from markup |
| [PDF](/modules/documents/pdf-rendering/) · [DOCX](/modules/documents/docx-rendering/) · [Email](/modules/documents/email-rendering/) · [CSV](/modules/documents/csv-io/) · [XLSX](/modules/documents/xlsx-rendering/) | Per-format rendering and options |
| [Existing PDF files](/modules/documents/pdf-files/) | Opening a PDF someone else wrote and editing it: passwords, repair, errors, limits against hostile files, text and images, the structure of a tagged file, pages, stamps, annotations, forms, signatures and their long-term validation, encryption, attachments, PDF/A, Factur-X and PDF/X-4, converting to PDF/A, saving |
| [Common Mistakes](/modules/documents/common-mistakes/) · [Troubleshooting](/modules/documents/troubleshooting/) | Pitfalls and fixes |

## Requirements

- .NET 10.0+

## License

Part of the [Pragmatic.Design](/modules/documents/overview/) ecosystem. See [Licensing](https://github.com/pragmatic-design/Pragmatic.Design/blob/main/docs/LICENSING.md).
Pragmatic.Documents is licensed under the **PolyForm Small Business 1.0.0** license (free for small
businesses; commercial license above the threshold).
