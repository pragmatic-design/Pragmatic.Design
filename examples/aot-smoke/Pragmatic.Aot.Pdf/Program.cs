using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf;

// A document rendered by the managed PDF engine, Native AOT: headings, a table long enough to break across pages, a
// QR code drawn as vectors, in the packaged Noto Sans the binary reads from its own resources. Then its pages counted,
// split and merged. Every check prints ok or FAIL; the last line is AOT-PDF-OK only when all of them pass.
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

// The engine is managed end to end: no native library is published with it, under the name it had until #851 or its
// cargo name.
string[] nativeNames = ["Pragmatic.Pdf.Native.dll", "libPragmatic.Pdf.Native.so", "libPragmatic.Pdf.Native.dylib", "libpragmatic_pdf_native.so", "libpragmatic_pdf_native.dylib"];
Check(!nativeNames.Any(name => File.Exists(Path.Combine(AppContext.BaseDirectory, name))), "no native PDF library in the publish output");

Console.WriteLine(failures == 0 ? "AOT-PDF-OK" : $"AOT-PDF-FAILED ({failures})");
return failures == 0 ? 0 : 1;
