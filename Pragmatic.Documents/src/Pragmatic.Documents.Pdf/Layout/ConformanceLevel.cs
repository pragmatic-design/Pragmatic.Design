using Pragmatic.Pdf;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>What each conformance asks of a rendered file: the PDF/A part and level it declares, and whether it is PDF/UA.</summary>
internal static class ConformanceLevel
{
    /// <summary>The PDF/A part (2 or 3) declared in <c>pdfaid:part</c>; 0 when the conformance is not PDF/A.</summary>
    public static int PdfAPart(PdfConformance conformance) => conformance switch
    {
        PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a => 2,
        PdfConformance.PdfA3b or PdfConformance.PdfA3u or PdfConformance.PdfA3a => 3,
        _ => 0,
    };

    /// <summary>The PDF/A level declared in <c>pdfaid:conformance</c>: B, U or A; null when the conformance is not PDF/A.</summary>
    public static string? PdfALevel(PdfConformance conformance) => conformance switch
    {
        PdfConformance.PdfA2b or PdfConformance.PdfA3b => "B",
        PdfConformance.PdfA2u or PdfConformance.PdfA3u => "U",
        PdfConformance.PdfA2a or PdfConformance.PdfA3a => "A",
        _ => null,
    };

    public static bool IsPdfA(PdfConformance conformance) => PdfAPart(conformance) > 0;

    public static bool IsPdfUA(PdfConformance conformance) => conformance == PdfConformance.PdfUA1;

    /// <summary>The name a message gives the conformance: PDF/A-2b, PDF/UA-1.</summary>
    public static string Name(PdfConformance conformance) => conformance switch
    {
        PdfConformance.PdfUA1 => "PDF/UA-1",
        _ when IsPdfA(conformance) => $"PDF/A-{PdfAPart(conformance)}{PdfALevel(conformance)!.ToLowerInvariant()}",
        _ => "no conformance",
    };
}
