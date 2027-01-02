using Pragmatic.Pdf;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>What each conformance asks of a rendered file: the PDF/A part and level it declares, whether it is PDF/UA or PDF/X, the version its header states.</summary>
internal static class ConformanceLevel
{
    /// <summary>The PDF/A part (1 to 4) declared in <c>pdfaid:part</c>; 0 when the conformance is not PDF/A.</summary>
    public static int PdfAPart(PdfConformance conformance) => conformance switch
    {
        PdfConformance.PdfA1b => 1,
        PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a => 2,
        PdfConformance.PdfA3b or PdfConformance.PdfA3u or PdfConformance.PdfA3a => 3,
        PdfConformance.PdfA4 => 4,
        _ => 0,
    };

    /// <summary>
    ///     The PDF/A level declared in <c>pdfaid:conformance</c>: B, U or A; null when the conformance is not PDF/A, and for
    ///     PDF/A-4, whose base profile declares none.
    /// </summary>
    public static string? PdfALevel(PdfConformance conformance) => conformance switch
    {
        PdfConformance.PdfA1b or PdfConformance.PdfA2b or PdfConformance.PdfA3b => "B",
        PdfConformance.PdfA2u or PdfConformance.PdfA3u => "U",
        PdfConformance.PdfA2a or PdfConformance.PdfA3a => "A",
        _ => null,
    };

    public static bool IsPdfA(PdfConformance conformance) => PdfAPart(conformance) > 0;

    public static bool IsPdfUA(PdfConformance conformance) => conformance == PdfConformance.PdfUA1;

    public static bool IsPdfX(PdfConformance conformance) => conformance == PdfConformance.PdfX4;

    /// <summary>Whether the file may hold embedded files: not PDF/A-1 or PDF/A-2, and not PDF/X-4.</summary>
    public static bool AllowsAttachments(PdfConformance conformance)
        => PdfAPart(conformance) is not (1 or 2) && !IsPdfX(conformance);

    /// <summary>
    ///     The version the header states: 1.4 for PDF/A-1, whose base is PDF 1.4; 2.0 for PDF/A-4; 1.6 for PDF/X-4, whose
    ///     base is PDF 1.6; 1.7 otherwise.
    /// </summary>
    public static string Version(PdfConformance conformance) => conformance switch
    {
        PdfConformance.PdfA1b => "1.4",
        PdfConformance.PdfA4 => "2.0",
        PdfConformance.PdfX4 => "1.6",
        _ => "1.7",
    };

    /// <summary>The name a message gives the conformance: PDF/A-2b, PDF/A-4, PDF/UA-1, PDF/X-4.</summary>
    public static string Name(PdfConformance conformance) => conformance switch
    {
        PdfConformance.PdfUA1 => "PDF/UA-1",
        PdfConformance.PdfX4 => "PDF/X-4",
        PdfConformance.PdfA4 => "PDF/A-4",
        _ when IsPdfA(conformance) => $"PDF/A-{PdfAPart(conformance)}{PdfALevel(conformance)!.ToLowerInvariant()}",
        _ => "no conformance",
    };
}
