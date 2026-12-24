using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>Millimetres (the model) to points (the page), and the page sizes.</summary>
internal static class Units
{
    public const double PointsPerMillimetre = 72.0 / 25.4;

    public static double Pt(double millimetres) => millimetres * PointsPerMillimetre;

    /// <summary>Width and height in points, portrait, for a page size. Custom has no dimensions in the model and is A4, as today.</summary>
    public static (double Width, double Height) PageSizePoints(PageSize size) => size switch
    {
        PageSize.A3 => (Pt(297), Pt(420)),
        PageSize.A5 => (Pt(148), Pt(210)),
        PageSize.Letter => (Pt(215.9), Pt(279.4)),
        PageSize.Legal => (Pt(215.9), Pt(355.6)),
        _ => (Pt(210), Pt(297)),
    };
}
