using System.Globalization;
using Pragmatic.Documents.Model;
using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Graphics;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     Watermarks: text or an image, turned about its centre, at an opacity, painted as an artifact of pagination. One under
///     the content is painted into the page's body before anything else; one over it, into the stream painted at the end,
///     after the header and footer.
/// </summary>
internal sealed partial class DocumentLayout
{
    /// <summary>The text size when the watermark sets none, in points.</summary>
    private const double WatermarkTextSize = 72;

    /// <summary>The baseline sits this far below the centre, in ems, so capitals centre on it.</summary>
    private const double WatermarkBaselineDrop = 0.35;

    private Watermark? _documentWatermark;

    /// <summary>The graphics state of each opacity a watermark uses, by resource name, written into the shared resources.</summary>
    private readonly Dictionary<double, string> _opacities = [];

    private Watermark? WatermarkOf(DocumentPage section) => section.Watermark ?? _documentWatermark;

    /// <summary>Every watermark the model sets, checked before anything is laid out.</summary>
    private static void CheckWatermarks(DocumentModel model)
    {
        if (model.Watermark is { } document)
            Check(document, "The document's watermark");
        for (var i = 0; i < model.Pages.Count; i++)
        {
            if (model.Pages[i].Watermark is { } section)
                Check(section, $"The watermark of section {i + 1}");
        }

        static void Check(Watermark watermark, string name)
        {
            if (watermark.Text is null == watermark.Image is null)
                throw new PdfRenderException($"{name} must be text or an image: set exactly one of Text and Image.");
            if (!double.IsFinite(watermark.Opacity) || watermark.Opacity is < 0 or > 1)
                throw new PdfRenderException($"{name} has an opacity of {watermark.Opacity.ToString(CultureInfo.InvariantCulture)}: it goes from 0 to 1.");
            if (watermark.Size is { } size && (!double.IsFinite(size) || size <= 0))
                throw new PdfRenderException($"{name} has a size of {size.ToString(CultureInfo.InvariantCulture)}: it is more than 0.");
            if (!double.IsFinite(watermark.Rotation))
                throw new PdfRenderException($"{name} has a rotation that is not a number.");
            if (!Enum.IsDefined(watermark.Anchor) || !Enum.IsDefined(watermark.Layer))
                throw new PdfRenderException($"{name} has an anchor or a layer that is not one.");
        }
    }

    /// <summary>Paints the watermark of the page just opened into its body, when it goes under the content.</summary>
    private void DrawWatermarkBehind()
    {
        if (WatermarkOf(_section) is { Layer: WatermarkLayer.BehindContent } watermark)
            DrawWatermark(_page!.Content, _page.Geometry, watermark);
    }

    /// <summary>
    ///     Paints a watermark: its box placed at its anchor inside the margins, turned about the box's centre, the text's
    ///     capitals centred on it, inside a saved graphics state so nothing it sets reaches what follows.
    /// </summary>
    private void DrawWatermark(ContentStreamBuilder content, PageGeometry geometry, Watermark watermark)
    {
        double width, height;
        Line? line = null;
        string? image = null;
        var textSize = watermark.Size ?? WatermarkTextSize;
        if (watermark.Text is { } text)
        {
            var style = TextStyle.Default with { FontSize = textSize, Color = Paint.Parse(watermark.Color ?? "#808080") };
            var items = _pool.RentItems();
            _shaper.Shape(text, style, items);
            line = _pool.RentLine();
            width = 0;
            foreach (var item in items)
            {
                line.Items.Add(item);
                line.Offsets.Add(width);
                width += item.Width;
            }

            line.Width = width;
            _pool.Return(items);
            height = textSize;
        }
        else
        {
            var (name, picture) = _images.Get(watermark.Image!);
            image = name;
            width = watermark.Size is { } mm ? Units.Pt(mm) : Math.Min(picture.Width, geometry.ContentWidth);
            height = width * picture.Height / picture.Width;
        }

        var centreX = watermark.Anchor switch
        {
            WatermarkAnchor.Left or WatermarkAnchor.TopLeft or WatermarkAnchor.BottomLeft => geometry.Left + width / 2,
            WatermarkAnchor.Right or WatermarkAnchor.TopRight or WatermarkAnchor.BottomRight => geometry.Width - geometry.Right - width / 2,
            _ => geometry.Left + geometry.ContentWidth / 2,
        };
        var centreFromTop = watermark.Anchor switch
        {
            WatermarkAnchor.Top or WatermarkAnchor.TopLeft or WatermarkAnchor.TopRight => geometry.Top + height / 2,
            WatermarkAnchor.Bottom or WatermarkAnchor.BottomLeft or WatermarkAnchor.BottomRight => geometry.ContentBottom - height / 2,
            _ => (geometry.Top + geometry.ContentBottom) / 2,
        };

        content.BeginArtifact("Watermark");
        content.SaveState();
        if (watermark.Opacity < 1)
            content.SetGraphicsState(Opacity(watermark.Opacity));
        var radians = watermark.Rotation * Math.PI / 180;
        var (sin, cos) = Math.SinCos(radians);
        content.Transform(cos, sin, -sin, cos, centreX, geometry.Height - centreFromTop);
        if (line is not null)
        {
            EmbeddedFont? font = null;
            var size = -1.0;
            Paint? fill = null;
            // Drawn in the box's own space, whose origin is its centre: a page height of zero makes the baseline given the PDF y's negative.
            PageComposer.DrawLine(content, line, -width / 2, textSize * WatermarkBaselineDrop, 0, ref font, ref size, ref fill);
            _pool.Return([line]);
        }
        else
        {
            content.DrawImage(image!, -width / 2, -height / 2, width, height);
        }

        content.RestoreState();
        content.EndMarkedContent();
    }

    /// <summary>The resource name of the graphics state that paints at <paramref name="opacity" />, added on first use.</summary>
    private string Opacity(double opacity)
    {
        if (!_opacities.TryGetValue(opacity, out var name))
        {
            name = "GS" + (_opacities.Count + 1).ToString(CultureInfo.InvariantCulture);
            _opacities[opacity] = name;
        }

        return name;
    }

    /// <summary>The <c>/ExtGState</c> dictionary for the shared resources: fill and stroke opacity for each one used; null when none is.</summary>
    private PdfDictionary? GraphicsStates()
    {
        if (_opacities.Count == 0)
            return null;
        var states = new PdfDictionary();
        foreach (var (opacity, name) in _opacities)
            states.Set(name, new PdfDictionary().Set("Type", "ExtGState").Set("ca", opacity).Set("CA", opacity));
        return states;
    }
}
