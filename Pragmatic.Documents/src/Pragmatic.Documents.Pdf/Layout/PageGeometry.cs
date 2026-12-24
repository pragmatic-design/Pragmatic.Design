using Pragmatic.Documents.Model;
using Pragmatic.Pdf.Archive;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;
using Pragmatic.Pdf.Graphics;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>The geometry of a page in points: its size and the box the content flows in.</summary>
internal sealed record PageGeometry(double Width, double Height, double Left, double Top, double Right, double Bottom)
{
    public double ContentWidth => Width - Left - Right;

    public double ContentBottom => Height - Bottom;

    public static PageGeometry From(PageSize size, PageOrientation orientation, Margins margins)
    {
        var (width, height) = Units.PageSizePoints(size);
        if (orientation == PageOrientation.Landscape)
            (width, height) = (height, width);
        return new PageGeometry(width, height, Units.Pt(margins.Left), Units.Pt(margins.Top), Units.Pt(margins.Right), Units.Pt(margins.Bottom));
    }
}
