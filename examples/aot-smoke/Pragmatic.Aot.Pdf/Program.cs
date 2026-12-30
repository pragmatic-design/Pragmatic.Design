using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf;
using Pragmatic.Pdf;

// A document rendered by the managed PDF engine, Native AOT: headings, a table long enough to break across pages, a
// QR code drawn as vectors, in the packaged Noto Sans the binary reads from its own resources. Then its pages counted,
// split and merged; then, through Pragmatic.Pdf, a PDF/A-3b file opened, filled, signed, read back and drawn to pixels.
// Every check prints ok or FAIL; the last line is AOT-PDF-OK only when all of them pass.
var failures = 0;

void Check(bool condition, string what)
{
    Console.WriteLine($"{(condition ? "ok  " : "FAIL")} {what}");
    if (!condition)
        failures++;
}

var model = new DocumentBuilder()
    .Title("AOT smoke")
    .Page(p =>
    {
        p.Heading("Invoice 2026-042", level: 1)
            .Text("A table that runs past the first page, and a code to pay it with.")
            .Table(t =>
            {
                t.Column(width: 100).Column(width: 40, align: TextAlign.Right).HeaderRow("Item", "Amount");
                for (var row = 1; row <= 120; row++)
                    t.Row($"Line {row}", $"{row * 10},00");
            })
            .Barcode("https://pragmaticdesign.net", BarcodeType.QrCode);
    })
    .Build();

// The packaged fonts and a fixed clock: the same bytes on every machine, a container with no fonts included.
var options = new PdfRenderOptions { PreferPackagedFonts = true, Now = new DateTimeOffset(2026, 12, 26, 0, 0, 0, TimeSpan.Zero) };
var pdf = PdfRenderer.Render(model, options: options);
Check(pdf.AsSpan(0, 5).SequenceEqual("%PDF-"u8), $"rendered a PDF ({pdf.Length} bytes)");
Check(PdfRenderer.Render(model, options: options).AsSpan().SequenceEqual(pdf), "a second render gives the same bytes");

var pages = PdfOperations.GetPageCount(pdf);
Check(pages >= 2, $"the table broke across pages ({pages})");

var first = PdfOperations.Split(pdf, 1, 1);
Check(PdfOperations.GetPageCount(first) == 1, "split took the first page");

var merged = PdfOperations.Merge(first, pdf);
Check(PdfOperations.GetPageCount(merged) == pages + 1, $"merge joined the pages ({PdfOperations.GetPageCount(merged)})");

// The low-level package on a file: rendered as PDF/A-3b with an attachment, opened, given a form that is filled, signed,
// and read back. Signing runs the hand-written CMS over the framework's RSA, which is what AOT must keep working.
var archival = PdfRenderer.Render(model, options: options with
{
    Conformance = PdfConformance.PdfA3b,
    Attachments = [new PdfAttachment { FileName = "invoice.xml", Content = "<invoice/>"u8.ToArray(), MimeType = "text/xml", Relationship = PdfAttachmentRelationship.Data }],
});
var opened = PdfDocument.Open(archival);
Check(opened.IsSuccess && opened.Value.PageCount == pages, "the rendered file opened with its pages");
var document = opened.Value;
var added = document.AddFields([new PdfFieldDefinition { Name = "approved_by", Type = PdfFieldType.Text, Page = 1, Bounds = new PdfRectangle(72, 72, 300, 94) }]);
var filled = document.FillFields(new Dictionary<string, string?> { ["approved_by"] = "Ada Lovelace" });
Check(added.IsSuccess && filled.IsSuccess, "a form field added and filled");

using (var key = RSA.Create(2048))
{
    var request = new CertificateRequest("CN=AOT smoke", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
    var signing = document.Sign(certificate, new PdfSignatureOptions { Bounds = new PdfRectangle(72, 120, 300, 170), Reason = "AOT smoke" });
    Check(signing.IsSuccess, "the document signed");
}

var saved = document.SaveIncremental();
Check(saved.IsSuccess && saved.Value.AsSpan().StartsWith(archival), "saved as an update of the rendered bytes");
var reopened = PdfDocument.Open(saved.Value).Value;
var signatures = reopened.ReadSignatures();
Check(signatures.IsSuccess && signatures.Value.Count == 1 && signatures.Value[0].IsValid && signatures.Value[0].CoversWholeDocument, "the signature verifies over the whole file");
var fields = reopened.ReadFields();
Check(fields.IsSuccess && fields.Value.Any(f => f.Name == "approved_by" && f.Value == "Ada Lovelace"), "the filled value read back");
var attachments = reopened.ReadAttachments();
Check(attachments.IsSuccess && attachments.Value.Count == 1 && attachments.Value[0].Content.Span.SequenceEqual("<invoice/>"u8), "the attachment read back");

// The signed page drawn to pixels by the managed rasterizer (#994): its text in the font the file embeds, and, asked for,
// the filled field and the signature from their appearance streams over it; then to PNG, and every page as a thumbnail.
var bare = reopened.RenderPage(1);
var annotated = reopened.RenderPage(1, new PdfPageRenderOptions { Annotations = true });
Check(bare.IsSuccess && bare.Value.Pixels.IndexOfAnyExcept((byte)255) >= 0, "the page drawn, its text in ink");
Check(annotated.IsSuccess && !annotated.Value.Pixels.SequenceEqual(bare.Value.Pixels), "the field and the signature drawn over it");
bare.Value.Dispose();
annotated.Value.Dispose();
var png = reopened.RenderPageToPng(1, new PdfPageRenderOptions { Dpi = 96, Annotations = true });
Check(png.IsSuccess && png.Value.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G']), $"the page as a PNG ({png.Value.Length} bytes)");
var thumbnails = reopened.RenderThumbnails(128);
Check(thumbnails.IsSuccess && thumbnails.Value.Count == pages, $"a thumbnail of every page ({thumbnails.Value.Count})");

// The engine is managed end to end: no native library is published with it, under the name it had until #851 or its
// cargo name.
string[] nativeNames = ["Pragmatic.Pdf.Native.dll", "libPragmatic.Pdf.Native.so", "libPragmatic.Pdf.Native.dylib", "libpragmatic_pdf_native.so", "libpragmatic_pdf_native.dylib"];
Check(!nativeNames.Any(name => File.Exists(Path.Combine(AppContext.BaseDirectory, name))), "no native PDF library in the publish output");

Console.WriteLine(failures == 0 ? "AOT-PDF-OK" : $"AOT-PDF-FAILED ({failures})");
return failures == 0 ? 0 : 1;
