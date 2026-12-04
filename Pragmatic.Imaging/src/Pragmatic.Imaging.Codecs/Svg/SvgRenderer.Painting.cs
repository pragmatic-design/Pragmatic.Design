using System.Globalization;
using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

internal sealed partial class SvgRenderer
{
    private void Shape(SvgFrame frame, SvgState state)
    {
        if (Outline(frame, state) is not { } outline)
            return;
        if (frame.Value("visibility")?.Trim() is "hidden" or "collapse")
            return;
        if (_clipping)
        {
            // In a clip path a shape is its geometry: no paint, no stroke, no opacity, filled with its clip-rule.
            var clipRule = frame.Value("clip-rule")?.Trim() == "evenodd" ? FillRule.EvenOdd : FillRule.NonZero;
            ImageDrawing.Fill(state.Canvas.Target, Mapped(outline, state.Transform), Opaque, clipRule, clip: state.Canvas.Mask);
            return;
        }

        var target = new SvgPaintTarget(frame, state, outline);
        var fill = Paint(target, "fill", SvgColor.Black);
        var stroke = Paint(target, "stroke", null);
        var style = stroke is null ? null : StrokeStyle(frame, state);
        if (fill is null && style is null)
            return;

        var opacity = Opacity(frame.Value("opacity"));
        if (opacity <= 0)
            return;
        // A fill and a stroke under one opacity overlap: drawn together on a layer so the fill does not show through the stroke.
        if (opacity < 1 && fill is not null && style is not null)
        {
            Group(frame, state, inner => Draw(frame, inner, outline, fill, stroke, style, 1));
            return;
        }

        Draw(frame, state, outline, fill, stroke, style, opacity);
    }

    private static void Draw(SvgFrame frame, SvgState state, VectorPath outline, Paint? fill, Paint? stroke, StrokeStyle? style, float opacity)
    {
        var canvas = state.Canvas;
        if (fill is not null)
        {
            var device = Mapped(outline, state.Transform);
            var rule = frame.Value("fill-rule")?.Trim() == "evenodd" ? FillRule.EvenOdd : FillRule.NonZero;
            ImageDrawing.Fill(canvas.Target, device, fill, rule, opacity: Opacity(frame.Value("fill-opacity")) * opacity, clip: canvas.Mask);
        }

        if (stroke is not null && style is not null)
        {
            var strokeOpacity = Opacity(frame.Value("stroke-opacity")) * opacity;
            if (Uniform(state.Transform, out var scale))
            {
                var device = Mapped(outline, state.Transform);
                ImageDrawing.Stroke(canvas.Target, device, stroke, Scaled(style, scale), opacity: strokeOpacity, clip: canvas.Mask);
            }
            else
            {
                ImageDrawing.StrokeTransformed(canvas.Target, outline, stroke, style, state.Transform, opacity: strokeOpacity, clip: canvas.Mask);
            }
        }
    }

    /// <summary>
    ///     A <c>fill</c> or <c>stroke</c>: a colour (<c>currentColor</c> the <c>color</c> property's), <c>none</c>, or a
    ///     reference, which is a paint server or, when it names none, its fallback, or nothing. A value that does not parse
    ///     is ignored, and the parent's stands.
    /// </summary>
    private Paint? Paint(SvgPaintTarget target, string name, SvgColor? initial)
    {
        for (var f = target.Frame; f is not null; f = f.Parent)
        {
            if (!f.Element.Specified.TryGetValue(name, out var text) || text.Trim().Equals("inherit", StringComparison.OrdinalIgnoreCase))
                continue;
            if (PaintValue(f, text.Trim(), target) is { } paint)
                return paint.Paint;
        }

        return initial is { } colour ? new SolidPaint(colour.ToRgba(1)) : null;
    }

    // The paint a value names, wrapped so "none" (a null paint) is told apart from a value that does not parse (null).
    private (Paint? Paint, bool _)? PaintValue(SvgFrame frame, string text, SvgPaintTarget target)
    {
        if (text.Equals("none", StringComparison.OrdinalIgnoreCase))
            return (null, true);
        if (text.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
        {
            var close = text.IndexOf(')');
            if (close < 0)
                return null;
            var reference = text[4..close].Trim().Trim('"', '\'');
            var server = reference.StartsWith('#') ? Find(reference[1..]) : null;
            if (server is not null && PaintServer(server, target) is { } paint)
                return paint;
            var fallback = text[(close + 1)..].Trim();
            if (fallback.Length == 0)
                return (null, true);
            return PaintValue(frame, fallback, target) ?? (null, true);
        }

        if (text.Equals("currentColor", StringComparison.OrdinalIgnoreCase))
            return (new SolidPaint(CurrentColor(frame).ToRgba(1)), true);
        return SvgColor.Parse(text) is { } colour ? (new SolidPaint(colour.ToRgba(1)), true) : null;
    }

    private static SvgColor CurrentColor(SvgFrame frame)
    {
        for (var f = frame; f is not null; f = f.Parent)
        {
            if (f.Element.Specified.TryGetValue("color", out var text) && SvgColor.Parse(text) is { } colour)
                return colour;
        }

        return SvgColor.Black;
    }

    /// <summary>The stroke's geometry in user units, or null when it draws nothing: a width of zero, or a dash pattern of zeros.</summary>
    private static StrokeStyle? StrokeStyle(SvgFrame frame, SvgState state)
    {
        var width = 1f;
        if (frame.Value("stroke-width") is { } widthText && SvgLength.Parse(widthText) is { } widthLength && widthLength.Value >= 0)
            width = widthLength.Resolve(frame.FontSize, PercentBase(state, Axis.Diagonal), frame.RootFontSize);
        if (!(width > 0))
            return null;

        var style = new StrokeStyle(width)
        {
            Cap = frame.Value("stroke-linecap")?.Trim() switch
            {
                "round" => LineCap.Round,
                "square" => LineCap.Square,
                _ => LineCap.Butt,
            },
            Join = frame.Value("stroke-linejoin")?.Trim() switch
            {
                "round" => LineJoin.Round,
                "bevel" => LineJoin.Bevel,
                _ => LineJoin.Miter,
            },
        };
        if (frame.Value("stroke-miterlimit") is { } limitText
            && float.TryParse(limitText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var limit) && limit >= 1)
            style = style with { MiterLimit = limit };

        if (Dashes(frame, state) is { } dashes)
        {
            var offset = frame.Value("stroke-dashoffset") is { } offsetText && SvgLength.Parse(offsetText) is { } offsetLength
                ? offsetLength.Resolve(frame.FontSize, PercentBase(state, Axis.Diagonal), frame.RootFontSize)
                : 0f;
            style = style with { Dashes = dashes, DashOffset = offset };
        }

        return style;
    }

    // The dash lengths, doubled when odd; null for none, a negative length, or lengths that add up to zero.
    private static float[]? Dashes(SvgFrame frame, SvgState state)
    {
        var text = frame.Value("stroke-dasharray")?.Trim();
        if (text is null || text == "none")
            return null;
        if (SvgLength.ParseList(text) is not { Count: > 0 } lengths)
            return null;
        var dashes = new float[lengths.Count % 2 == 0 ? lengths.Count : lengths.Count * 2];
        var total = 0f;
        for (var i = 0; i < dashes.Length; i++)
        {
            var value = lengths[i % lengths.Count].Resolve(frame.FontSize, PercentBase(state, Axis.Diagonal), frame.RootFontSize);
            if (value < 0)
                return null;
            dashes[i] = value;
            total += value;
        }

        return total > 0 ? dashes : null;
    }

    private static StrokeStyle Scaled(StrokeStyle style, float scale)
    {
        if (scale == 1)
            return style;
        var dashes = new float[style.Dashes.Count];
        for (var i = 0; i < dashes.Length; i++)
            dashes[i] = style.Dashes[i] * scale;
        return style with { Width = style.Width * scale, Dashes = dashes, DashOffset = style.DashOffset * scale };
    }

    // True when the transform scales both axes alike, with no skew: a stroke can then be drawn after it, its width scaled.
    private static bool Uniform(Matrix3x2 m, out float scale)
    {
        var x = new Vector2(m.M11, m.M12);
        var y = new Vector2(m.M21, m.M22);
        scale = x.Length();
        return MathF.Abs(x.Length() - y.Length()) <= 1e-4f * scale && MathF.Abs(Vector2.Dot(x, y)) <= 1e-4f * scale * scale;
    }

    /// <summary>An opacity: a number or a percentage, clamped to 0..1; 1 when absent or invalid.</summary>
    private static float Opacity(string? text)
    {
        if (text is null)
            return 1;
        var trimmed = text.Trim();
        var percent = trimmed.EndsWith('%');
        if (percent)
            trimmed = trimmed[..^1];
        return float.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? Math.Clamp(percent ? value / 100 : value, 0, 1)
            : 1;
    }

    private static VectorPath Mapped(VectorPath path, Matrix3x2 transform)
    {
        var mapped = new VectorPath();
        mapped.Append(path, transform);
        return mapped;
    }
}
