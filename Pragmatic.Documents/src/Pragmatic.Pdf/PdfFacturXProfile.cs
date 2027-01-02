namespace Pragmatic.Pdf;

/// <summary>
///     The Factur-X 1.0 and ZUGFeRD 2 profiles: how much of EN 16931 the invoice's XML carries. Each has the guideline
///     identifier the XML must declare in <c>GuidelineSpecifiedDocumentContextParameter</c>.
/// </summary>
public enum PdfFacturXProfile
{
    /// <summary>MINIMUM: the totals and the parties, not an invoice in France or Germany. <c>urn:factur-x.eu:1p0:minimum</c>.</summary>
    Minimum,

    /// <summary>BASIC WL: MINIMUM with the document's details, no lines. <c>urn:factur-x.eu:1p0:basicwl</c>.</summary>
    BasicWL,

    /// <summary>BASIC: a subset of EN 16931 with lines. <c>urn:cen.eu:en16931:2017#compliant#urn:factur-x.eu:1p0:basic</c>.</summary>
    Basic,

    /// <summary>EN 16931: the European standard's core invoice. <c>urn:cen.eu:en16931:2017</c>.</summary>
    EN16931,

    /// <summary>EXTENDED: EN 16931 and more. <c>urn:cen.eu:en16931:2017#conformant#urn:factur-x.eu:1p0:extended</c>.</summary>
    Extended,

    /// <summary>XRECHNUNG: the German CIUS, attached as <c>xrechnung.xml</c>. <c>urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_…</c>.</summary>
    XRechnung,
}
