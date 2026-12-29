using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Rendering.Patterns;
using Pragmatic.Pdf.Rendering.Shadings;

namespace Pragmatic.Pdf.Rendering;

internal sealed partial class ContentRenderer
{
    // A tile holds at most this many pixels a side, and this many in all; a cell finer than the device is drawn at the
    // device's resolution, one coarser is drawn smaller and stretched.
    private const int MaxTileSide = 4096;
    private const long MaxTilePixels = 4L * 1024 * 1024;

    // The tiling patterns whose cells are being drawn, shared with the renderers drawing them: a cell that paints with its
    // own pattern, directly or through another, paints nothing there.
    private HashSet<PdfStream> _cells = new(ReferenceEqualityComparer.Instance);

    // The matrix of the content stream being run as it began: the page's, or a form's through its /Matrix.
    private Matrix3x2 _baseCtm;

    // The colour of an uncoloured tiling pattern while its cell is drawn; null otherwise.
    private Rgba? _cellColour;

    // The tile drawn last, kept for the next shape painted with the same pattern: a line of text paints glyph after glyph.
    private (TilingPattern Pattern, ImagePattern Paint)? _lastTile;

    private PixelRectangle Page => new(0, 0, _target.Width, _target.Height);

    /// <summary>
    ///     What a fill or a stroke paints with, over <paramref name="area" /> of the device: the colour, or the pattern drawn
    ///     there. Null when it paints nothing: a Separation of the colorant None, a pattern missing or not drawable.
    /// </summary>
    private Paint? PaintOf(bool fill, PixelRectangle area)
    {
        var space = fill ? _state.FillSpace : _state.StrokeSpace;
        if (space.Kind != RenderColourSpaceKind.Pattern)
            return space.PaintsNothing ? null : fill ? _state.FillColour : _state.StrokeColour;
        return (fill ? _state.FillPattern : _state.StrokePattern) switch
        {
            ShadingPattern shading => ShadingPaint(shading.Shading, shading.ToDevice, area, shading.Shading.Background),
            TilingPattern tiling => TilePaint(tiling),
            _ => null,
        };
    }

    // The pattern a scn names (§8.7.3.1), placed by its matrix and the matrix this content stream began with. An uncoloured
    // tiling pattern takes its colour from the components before the name, in the space under the pattern space.
    private RenderPattern? SelectPattern(PdfDictionary? resources, string name, RenderColourSpace? underlying)
    {
        if (reader.Get<PdfDictionary>(resources, "Pattern") is not { } patterns || reader.Resolve(patterns[name]) is not PdfDictionary pattern)
            return null;
        var toDevice = (MatrixOf(pattern) ?? Matrix3x2.Identity) * _baseCtm;
        switch (Integer(pattern, "PatternType"))
        {
            case 2:
                return ShadingReader.Load(reader, pattern["Shading"], resources) is { } shading ? new ShadingPattern(shading, toDevice) : null;
            case 1 when pattern is PdfStream cell:
                var xStep = Number(pattern, "XStep") ?? 0f;
                var yStep = Number(pattern, "YStep") ?? 0f;
                if (xStep == 0 || yStep == 0 || reader.Get<PdfArray>(pattern, "BBox") is not { Count: 4 } box || Corners(box) is not { } bounds
                    || bounds.Z <= bounds.X || bounds.W <= bounds.Y)
                    return null;
                Rgba? colour = null;
                if (Integer(pattern, "PaintType") == 2)
                {
                    if (underlying is null || underlying.Kind == RenderColourSpaceKind.Pattern || !Floats(underlying.Components, skip: 1))
                        return null;
                    colour = underlying.ToRgba(_numbers.AsSpan(0, underlying.Components));
                }

                return new TilingPattern(cell, bounds, xStep, yStep, colour, toDevice);
            default:
                return null;
        }
    }

    // sh (§8.7.4.2): the shading over the whole clip, in user space, within its box; its background is not painted.
    private void PaintShading(PdfDictionary? resources, string name)
    {
        if (Hidden)
            return;
        if (reader.Get<PdfDictionary>(resources, "Shading") is not { } shadings || ShadingReader.Load(reader, shadings[name], resources) is not { } shading)
            return;
        var area = Page;
        if (shading.Box is { } box)
            area = Area(DevicePath(new VectorPath().AddRectangle(box.X, box.Y, box.Z - box.X, box.W - box.Y)), 1f);
        if (ShadingPaint(shading, _state.Ctm, area, null) is not { } paint)
            return;
        var region = new VectorPath().AddRectangle(area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top);
        var canvas = Canvas();
        ImageDrawing.Fill(canvas, region, paint, FillRule.NonZero, opacity: _state.FillAlpha, clip: Clip);
        Composite(canvas, area);
    }

    // The shading drawn over an area of the device, as a layer: transparent where it does not reach and has no background,
    // and outside its box.
    private ImageSample? ShadingPaint(Shading shading, Matrix3x2 toDevice, PixelRectangle area, Rgba? background)
    {
        area = area.Intersect(Page);
        if (area.IsEmpty || !Matrix3x2.Invert(toDevice, out var toShading))
            return null;
        using var layer = new PixelBuffer(area.Right - area.Left, area.Bottom - area.Top);
        var pixels = layer.Pixels;
        if (background is { } colour)
        {
            for (var i = 0; i < pixels.Length; i += 4)
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (colour.R, colour.G, colour.B, 255);
        }
        else
        {
            pixels.Clear();
        }

        shading.Paint(layer, area.Left, area.Top, toDevice, reader.Budget);
        if (shading.Box is { } box)
            ClearOutside(layer, area, toShading, box);
        return new ImageSample(layer, Matrix3x2.CreateTranslation(area.Left, area.Top), smooth: false);
    }

    private static void ClearOutside(PixelBuffer layer, PixelRectangle area, Matrix3x2 toShading, Vector4 box)
    {
        for (var y = 0; y < layer.Height; y++)
        {
            var row = layer.Row(y);
            for (var x = 0; x < layer.Width; x++)
            {
                var point = Vector2.Transform(new Vector2(area.Left + x + 0.5f, area.Top + y + 0.5f), toShading);
                if (point.X < box.X || point.X > box.Z || point.Y < box.Y || point.Y > box.W)
                    row.Slice(x * 4, 4).Clear();
            }
        }
    }

    // Whole device pixels covering a device path, widened by a margin, within the page; the page for a path that is not
    // finite.
    private PixelRectangle Area(VectorPath device, float margin)
    {
        var points = device.Points;
        if (points.IsEmpty)
            return default;
        var (min, max) = (points[0], points[0]);
        foreach (var point in points)
            (min, max) = (Vector2.Min(min, point), Vector2.Max(max, point));
        if (!float.IsFinite(min.X) || !float.IsFinite(min.Y) || !float.IsFinite(max.X) || !float.IsFinite(max.Y) || !float.IsFinite(margin))
            return Page;
        return new PixelRectangle((int)Math.Clamp(MathF.Floor(min.X - margin), -1, _target.Width), (int)Math.Clamp(MathF.Floor(min.Y - margin), -1, _target.Height),
            (int)Math.Clamp(MathF.Ceiling(max.X + margin) + 1, 0, _target.Width), (int)Math.Clamp(MathF.Ceiling(max.Y + margin) + 1, 0, _target.Height)).Intersect(Page);
    }

    private int Integer(PdfDictionary dictionary, string key) =>
        reader.Resolve(dictionary[key]) is PdfNumber number && double.IsFinite(number.Value) ? (int)Math.Clamp(number.Value, int.MinValue, int.MaxValue) : 0;
}
