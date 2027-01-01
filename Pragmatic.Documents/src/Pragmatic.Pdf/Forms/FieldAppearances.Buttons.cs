using Pragmatic.Pdf.Graphics;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Forms;

internal sealed partial class FieldAppearances
{
    // The control points that draw a quarter circle as a Bézier curve, as a fraction of the radius.
    private const double Kappa = 0.5523;

    /// <summary>A check box's appearance in one state: the frame, and the check mark when it is on.</summary>
    public PdfReference CheckBox(PdfDictionary widget, PdfRectangle rect, bool on, DefaultAppearance da)
    {
        var width = Math.Max(1, rect.Width);
        var height = Math.Max(1, rect.Height);
        using var content = new ContentStreamBuilder(256);
        Frame(content, widget, width, height, background: null);
        if (on)
        {
            // Two strokes, a sixth of the side thick, from the left middle down and up to the top right.
            var side = Math.Min(width, height);
            var x0 = width / 2 - side * 0.3;
            var y0 = height / 2;
            content.SetStrokeColor(da.R, da.G, da.B);
            content.SetLineWidth(side / 6);
            content.MoveTo(x0, y0);
            content.LineTo(x0 + side * 0.22, y0 - side * 0.25);
            content.LineTo(x0 + side * 0.6, y0 + side * 0.3);
            content.Stroke();
        }

        return Write(content, width, height, null);
    }

    /// <summary>A radio button's appearance in one state: a circle, and a dot inside it when it is on.</summary>
    public PdfReference RadioButton(PdfRectangle rect, bool on, DefaultAppearance da)
    {
        var width = Math.Max(1, rect.Width);
        var height = Math.Max(1, rect.Height);
        var radius = Math.Min(width, height) / 2;
        using var content = new ContentStreamBuilder(256);
        content.SetStrokeColor(0, 0, 0);
        content.SetLineWidth(Math.Max(0.5, radius / 8));
        Circle(content, width / 2, height / 2, radius - radius / 8);
        content.Stroke();
        if (on)
        {
            content.SetFillColor(da.R, da.G, da.B);
            Circle(content, width / 2, height / 2, radius / 2);
            content.Fill();
        }

        return Write(content, width, height, null);
    }

    /// <summary>A push button's appearance: the frame on a light gray face.</summary>
    public PdfReference PushButton(PdfDictionary widget, PdfRectangle rect)
    {
        var width = Math.Max(1, rect.Width);
        var height = Math.Max(1, rect.Height);
        using var content = new ContentStreamBuilder(128);
        Frame(content, widget, width, height, background: 0.85);
        return Write(content, width, height, null);
    }

    private static void Circle(ContentStreamBuilder content, double x, double y, double r)
    {
        var k = r * Kappa;
        content.MoveTo(x + r, y);
        content.CurveTo(x + r, y + k, x + k, y + r, x, y + r);
        content.CurveTo(x - k, y + r, x - r, y + k, x - r, y);
        content.CurveTo(x - r, y - k, x - k, y - r, x, y - r);
        content.CurveTo(x + k, y - r, x + r, y - k, x + r, y);
    }
}
