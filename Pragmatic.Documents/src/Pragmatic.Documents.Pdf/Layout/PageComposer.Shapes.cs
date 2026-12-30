using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Layout;

// Shapes: rules, images, rectangles, block frames and box edges, each setting colour and width only when they change. An
// image and a filled rectangle (a barcode's modules) are content of the current element; a rule, a frame, a background and
// an edge are artifacts.
internal sealed partial class PageComposer
{
    public void DrawRule(double x, double y, double width, double thickness, Rgb color)
    {
        MarkArtifact();
        Fill(x, y, width, thickness, color);
    }

    /// <summary>Paints an image with its top-left corner at (x, y) from the page's top-left, in points.</summary>
    public void DrawImage(string resourceName, double x, double y, double width, double height)
    {
        MarkContent();
        _body.DrawImage(resourceName, LocalX(x), LocalY(y + height), width, height);
    }

    /// <summary>Strokes a rectangle; the stroke colour and width are set only when they change.</summary>
    public void StrokeRectangle(double x, double y, double width, double height, double lineWidth, Rgb color)
    {
        MarkArtifact();
        if (_stroke != color)
        {
            _body.SetStrokeColor(color.R, color.G, color.B);
            _stroke = color;
        }

        if (_lineWidth != lineWidth)
        {
            _body.SetLineWidth(lineWidth);
            _lineWidth = lineWidth;
        }

        _body.Rectangle(LocalX(x), LocalY(y + height), width, height);
        _body.Stroke();
    }

    /// <summary>Fills a rectangle as content of the current element, as a barcode's modules are.</summary>
    public void FillRectangle(double x, double y, double width, double height, Rgb color)
    {
        MarkContent();
        Fill(x, y, width, height, color);
    }

    /// <summary>Fills a rectangle as an artifact, as a table cell's background is.</summary>
    public void FillBackground(double x, double y, double width, double height, Rgb color)
    {
        MarkArtifact();
        Fill(x, y, width, height, color);
    }

    private void Fill(double x, double y, double width, double height, Rgb color)
    {
        if (_fill != color)
        {
            _body.SetFillColor(color.R, color.G, color.B);
            _fill = color;
        }

        _body.Rectangle(LocalX(x), LocalY(y + height), width, height);
        _body.Fill();
    }

    /// <summary>A block's frame: its background under the whole box, then its border inside the box's edge.</summary>
    public void DrawFrame(in BlockBox box, double x, double y, double width, double height)
    {
        MarkArtifact();
        if (box.Background is { } background)
            Fill(x, y, width, height, background);
        if (box.HasBorder)
            StrokeEdges(x, y, width, height, box.BorderWidth, box.BorderStyle, box.BorderColor, true, true, true, true);
    }

    /// <summary>
    ///     Strokes the chosen edges of a box, the stroke lying inside the box or, for a table cell
    ///     (<paramref name="centred" />), centred on its edge, so the edge two cells share is one stroke as in
    ///     Typst's grid; dashed and dotted by a dash pattern, double as two strokes a third as wide with a
    ///     third between them.
    /// </summary>
    public void StrokeEdges(double x, double y, double width, double height, double lineWidth, BorderStyle style, Rgb color, bool top, bool right, bool bottom, bool left, bool centred = false)
    {
        if (style == BorderStyle.None || lineWidth <= 0)
            return;
        MarkArtifact();
        if (style == BorderStyle.Double)
        {
            var third = lineWidth / 3;
            // Inside: the outer stroke on the box's edge, the inner two thirds in. Centred: one third either side of it.
            var outer = centred ? third : 0;
            var inner = centred ? third : 2 * third;
            StrokeEdges(x - outer, y - outer, width + 2 * outer, height + 2 * outer, third, BorderStyle.Solid, color, top, right, bottom, left, centred);
            StrokeEdges(x + inner, y + inner, width - 2 * inner, height - 2 * inner, third, BorderStyle.Solid, color, top, right, bottom, left, centred);
            return;
        }

        if (_stroke != color)
        {
            _body.SetStrokeColor(color.R, color.G, color.B);
            _stroke = color;
        }

        if (_lineWidth != lineWidth)
        {
            _body.SetLineWidth(lineWidth);
            _lineWidth = lineWidth;
        }

        if (style != _dash)
        {
            if (style == BorderStyle.Dashed)
                _body.SetDash(3 * lineWidth, 2 * lineWidth);
            else if (style == BorderStyle.Dotted)
                _body.SetDash(lineWidth, lineWidth);
            else
                _body.ClearDash();
            _dash = style;
        }

        // The stroke is centred on the path: inside the box, the path runs half a width in from its edge.
        var half = lineWidth / 2;
        var inset = centred ? 0 : half;
        var x0 = LocalX(x) + inset;
        var x1 = LocalX(x) + width - inset;
        var y0 = LocalY(y + inset);
        var y1 = LocalY(y + height - inset);
        if (top && right && bottom && left)
        {
            _body.Rectangle(x0, y1, x1 - x0, y0 - y1);
            _body.Stroke();
            return;
        }

        if (top)
            Edge(x0 - half, y0, x1 + half, y0);
        if (bottom)
            Edge(x0 - half, y1, x1 + half, y1);
        if (left)
            Edge(x0, y0 + half, x0, y1 - half);
        if (right)
            Edge(x1, y0 + half, x1, y1 - half);

        void Edge(double ax, double ay, double bx, double by)
        {
            _body.MoveTo(ax, ay);
            _body.LineTo(bx, by);
            _body.Stroke();
        }
    }

    private BorderStyle _dash = BorderStyle.Solid;
}
