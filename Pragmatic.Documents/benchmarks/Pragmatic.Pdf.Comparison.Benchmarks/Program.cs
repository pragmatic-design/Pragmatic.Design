using BenchmarkDotNet.Running;
using Pragmatic.Pdf.Comparison.Benchmarks;

// `corpus <pdfs> <drawn> <report.md>` compares every page MuPDF drew of a public corpus with this renderer's drawing of it
// (scripts/pdf-corpus.mjs runs it); `text <pdfs> <read> <report.md>` compares the text MuPDF read of it with this
// library's and PdfPig's (scripts/pdf-corpus.mjs --text runs it), PdfPig in a child process of its own, `pig`.
// `verify` draws every page of the set with both renderers once and compares them, without timing anything: it throws,
// and exits non-zero, when they differ. Any other arguments go to BenchmarkDotNet,
// whose setup runs the same check.
if (args is ["corpus", var pdfs, var drawn, var report])
    return CorpusComparison.Run(pdfs, drawn, report);

if (args is ["text", var textPdfs, var read, var textReport])
    return TextCorpusComparison.Run(textPdfs, read, textReport);

if (args is ["pig", var pigPdf, var pigPages])
    return PdfPigText.Print(pigPdf, int.Parse(pigPages, System.Globalization.CultureInfo.InvariantCulture));

if (args is ["verify"])
{
    foreach (var file in new[] { "typst-1000.pdf", "migradoc-1000.pdf", "invoice-qr.pdf", "form-pymupdf.pdf" })
    {
        var benchmark = new PageRenderBenchmarks { File = file };
        benchmark.Setup();
        benchmark.Cleanup();
    }

    return 0;
}

BenchmarkSwitcher.FromAssembly(typeof(PageRenderBenchmarks).Assembly).Run(args);
return 0;
