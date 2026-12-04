using System.Globalization;
using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

internal sealed partial class SvgRenderer
{
    /// <summary>
    ///     The paint a gradient makes for a shape: null, so the reference's fallback stands, when
    ///     <paramref name="server" /> is no gradient, has no stop, or needs a bounding box the shape does not have; a null
    ///     paint, which is <c>none</c>, when its transform or radius leaves nothing to draw; a solid colour when it has one
    ///     stop or no length; otherwise the gradient, laid out in the user space the shape is drawn in or in its bounding
    ///     box, and mapped onto the image.
    /// </summary>
    private (Paint? Paint, bool _)? PaintServer(SvgElement server, SvgPaintTarget target)
    {
        if (server.Name is not ("linearGradient" or "radialGradient"))
            return null;
        var chain = GradientChain(server);
        var stops = Stops(chain);
        if (stops.Count == 0)
            return null;
        if (stops.Count == 1)
            return (new SolidPaint(stops[0].Colour), true);

        var boundingBox = !string.Equals(Inherited(chain, "gradientUnits", null)?.Trim(), "userSpaceOnUse", StringComparison.Ordinal);
        var units = Matrix3x2.Identity;
        if (boundingBox)
        {
            if (target.Box is not { HasArea: true } box)
                return null;
            units = box.UnitSquare;
        }

        var gradientTransform = AboutOrigin(SvgTransform.Parse(Inherited(chain, "gradientTransform", null)), DocumentFrame(server), target.State);
        var toDevice = gradientTransform * units * target.State.Transform;
        if (!Invertible(toDevice))
            return (null, true);
        var spread = Inherited(chain, "spreadMethod", null)?.Trim() switch
        {
            "reflect" => SpreadMethod.Reflect,
            "repeat" => SpreadMethod.Repeat,
            _ => SpreadMethod.Pad,
        };
        var last = new SolidPaint(stops[^1].Colour);

        float Coordinate(string name, string? kind, string fallback, Axis axis)
        {
            var text = Inherited(chain, name, kind) ?? fallback;
            if (SvgLength.Parse(text) is not { } length)
                length = SvgLength.Parse(fallback)!.Value;
            if (!boundingBox)
                return length.Resolve(target.Frame.FontSize, PercentBase(target.State, axis), target.Frame.RootFontSize);
            return length.Unit == SvgUnit.Percent ? length.Value / 100 : length.Resolve(target.Frame.FontSize, 1, target.Frame.RootFontSize);
        }

        if (server.Name == "linearGradient")
        {
            var start = new Vector2(Coordinate("x1", "linearGradient", "0%", Axis.X), Coordinate("y1", "linearGradient", "0%", Axis.Y));
            var end = new Vector2(Coordinate("x2", "linearGradient", "100%", Axis.X), Coordinate("y2", "linearGradient", "0%", Axis.Y));
            return start == end ? (last, true) : (SvgGradientPaint.Linear(start, end, stops, spread, toDevice), true);
        }

        var centre = new Vector2(Coordinate("cx", "radialGradient", "50%", Axis.X), Coordinate("cy", "radialGradient", "50%", Axis.Y));
        var radius = Coordinate("r", "radialGradient", "50%", Axis.Diagonal);
        if (radius < 0)
            return (null, true);
        if (radius == 0)
            return (last, true);
        // The focal point defaults to the centre, coordinate by coordinate.
        var focal = new Vector2(
            Inherited(chain, "fx", "radialGradient") is null ? centre.X : Coordinate("fx", "radialGradient", "50%", Axis.X),
            Inherited(chain, "fy", "radialGradient") is null ? centre.Y : Coordinate("fy", "radialGradient", "50%", Axis.Y));
        var focalRadius = Coordinate("fr", "radialGradient", "0%", Axis.Diagonal);
        if (focalRadius < 0)
            return (null, true);
        // SVG 1.1 moved a focal point outside the end circle onto it; SVG 2, and the references, leave it where it is, and
        // the gradient is then a cone, with no colour outside it.
        return (SvgGradientPaint.TwoCircles(focal, focalRadius, centre, radius, stops, spread, toDevice), true);
    }

    // The gradient, then each gradient its href names, as far as a reference that is to no gradient, or to one already in it.
    private List<SvgElement> GradientChain(SvgElement gradient)
    {
        var chain = new List<SvgElement> { gradient };
        for (var next = Reference(gradient.Attribute("href")); next is { Name: "linearGradient" or "radialGradient" } && !chain.Contains(next);
             next = Reference(next.Attribute("href")))
            chain.Add(next);
        return chain;
    }

    // An attribute from the first gradient of the chain that has it; only from one of the kind given, when one is.
    private static string? Inherited(List<SvgElement> chain, string name, string? kind)
    {
        foreach (var gradient in chain)
        {
            if ((kind is null || gradient.Name == kind) && gradient.Attribute(name) is { } value)
                return value;
        }

        return null;
    }

    // The stops of the first gradient in the chain that has any: offsets clamped to 0..1, none before the one ahead of it.
    private static List<GradientStop> Stops(List<SvgElement> chain)
    {
        var stops = new List<GradientStop>();
        foreach (var gradient in chain)
        {
            var previous = 0f;
            var frame = DocumentFrame(gradient);
            foreach (var stop in gradient.Children)
            {
                if (stop.Name != "stop")
                    continue;
                var offset = Math.Max(Offset(stop.Attribute("offset")), previous);
                previous = offset;
                var stopFrame = new SvgFrame(stop, frame);
                var colourText = stopFrame.Value("stop-color")?.Trim();
                var colour = colourText is null ? SvgColor.Black
                    : colourText.Equals("currentColor", StringComparison.OrdinalIgnoreCase) ? CurrentColor(stopFrame)
                    : SvgColor.Parse(colourText) ?? SvgColor.Black;
                stops.Add(new GradientStop(offset, colour.ToRgba(Opacity(stopFrame.Value("stop-opacity")))));
            }

            if (stops.Count > 0)
                return stops;
        }

        return stops;
    }

    // A stop's offset: a number or a percentage, clamped to 0..1; 0 when absent or invalid.
    private static float Offset(string? text)
    {
        if (text is null)
            return 0;
        var trimmed = text.Trim();
        var percent = trimmed.EndsWith('%');
        if (percent)
            trimmed = trimmed[..^1];
        return float.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? Math.Clamp(percent ? value / 100 : value, 0, 1)
            : 0;
    }

    /// <summary>
    ///     The element as it stands in the document: a frame for it with a frame for each of its ancestors, which is what an
    ///     element drawn because something refers to it (a gradient's stops, a clip path's content) inherits from.
    /// </summary>
    private static SvgFrame DocumentFrame(SvgElement element) =>
        new(element, element.Parent is { } parent ? DocumentFrame(parent) : null);
}
