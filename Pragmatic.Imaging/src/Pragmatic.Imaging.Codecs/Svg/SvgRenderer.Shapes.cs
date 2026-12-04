using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

internal sealed partial class SvgRenderer
{
    private enum Axis
    {
        X,
        Y,
        Diagonal,
    }

    /// <summary>
    ///     The shape's outline in its user units, or null when the shape draws nothing: a rectangle, circle or ellipse
    ///     with a size not above zero, a polyline with fewer than two points.
    /// </summary>
    private static VectorPath? Outline(SvgFrame frame, SvgState state)
    {
        switch (frame.Element.Name)
        {
            case "rect":
                return Rectangle(frame, state);
            case "circle":
            {
                var r = Length(frame, state, "r", Axis.Diagonal, 0);
                return r > 0
                    ? new VectorPath().AddEllipse(Length(frame, state, "cx", Axis.X, 0), Length(frame, state, "cy", Axis.Y, 0), r, r)
                    : null;
            }

            case "ellipse":
            {
                var rx = Auto(frame, state, "rx", Axis.X);
                var ry = Auto(frame, state, "ry", Axis.Y);
                rx ??= ry;
                ry ??= rx;
                return rx > 0 && ry > 0
                    ? new VectorPath().AddEllipse(Length(frame, state, "cx", Axis.X, 0), Length(frame, state, "cy", Axis.Y, 0), rx.Value, ry.Value)
                    : null;
            }

            case "line":
                return new VectorPath()
                    .MoveTo(Length(frame, state, "x1", Axis.X, 0), Length(frame, state, "y1", Axis.Y, 0))
                    .LineTo(Length(frame, state, "x2", Axis.X, 0), Length(frame, state, "y2", Axis.Y, 0));
            case "polyline":
            case "polygon":
                return Points(frame.Attribute("points"), frame.Element.Name == "polygon");
            case "path":
            {
                var path = SvgPathData.Parse(frame.Attribute("d"));
                return path.IsEmpty ? null : path;
            }

            default:
                return null;
        }
    }

    private static VectorPath? Rectangle(SvgFrame frame, SvgState state)
    {
        var x = Length(frame, state, "x", Axis.X, 0);
        var y = Length(frame, state, "y", Axis.Y, 0);
        var width = Length(frame, state, "width", Axis.X, 0);
        var height = Length(frame, state, "height", Axis.Y, 0);
        if (!(width > 0) || !(height > 0))
            return null;
        var rx = Auto(frame, state, "rx", Axis.X);
        var ry = Auto(frame, state, "ry", Axis.Y);
        rx ??= ry;
        ry ??= rx;
        var radiusX = Math.Min(Math.Max(rx ?? 0, 0), width / 2);
        var radiusY = Math.Min(Math.Max(ry ?? 0, 0), height / 2);
        if (radiusX <= 0 || radiusY <= 0)
            return new VectorPath().AddRectangle(x, y, width, height);

        return new VectorPath()
            .MoveTo(x + radiusX, y)
            .LineTo(x + width - radiusX, y)
            .ArcTo(radiusX, radiusY, 0, false, true, x + width, y + radiusY)
            .LineTo(x + width, y + height - radiusY)
            .ArcTo(radiusX, radiusY, 0, false, true, x + width - radiusX, y + height)
            .LineTo(x + radiusX, y + height)
            .ArcTo(radiusX, radiusY, 0, false, true, x, y + height - radiusY)
            .LineTo(x, y + radiusY)
            .ArcTo(radiusX, radiusY, 0, false, true, x + radiusX, y)
            .Close();
    }

    private static VectorPath? Points(string? text, bool closed)
    {
        if (text is null)
            return null;
        var scanner = new SvgScanner(text);
        var path = new VectorPath();
        var count = 0;
        scanner.SkipSpaces();
        while (scanner.TryNumber(out var x))
        {
            scanner.SkipSeparator();
            if (!scanner.TryNumber(out var y))
                break;
            if (count == 0)
                path.MoveTo(x, y);
            else
                path.LineTo(x, y);
            count++;
            scanner.SkipSeparator();
        }

        if (count < 2)
            return null;
        return closed ? path.Close() : path;
    }

    /// <summary>
    ///     An attribute as a length in user units: percentages of the viewport's width, height, or its normalised diagonal;
    ///     <paramref name="fallback" /> when it is absent or does not parse.
    /// </summary>
    private static float Length(SvgFrame frame, SvgState state, string name, Axis axis, float fallback)
    {
        var text = frame.Attribute(name);
        return SvgLength.Parse(text) is { } length ? length.Resolve(frame.FontSize, PercentBase(state, axis), frame.RootFontSize) : fallback;
    }

    // A radius that may be "auto" or absent: null then, so the other radius stands in.
    private static float? Auto(SvgFrame frame, SvgState state, string name, Axis axis)
    {
        var text = frame.Attribute(name);
        if (text is null || text.Trim() == "auto")
            return null;
        return SvgLength.Parse(text) is { } length && length.Value >= 0 ? length.Resolve(frame.FontSize, PercentBase(state, axis), frame.RootFontSize) : null;
    }

    private static float PercentBase(SvgState state, Axis axis) => axis switch
    {
        Axis.X => state.ViewportWidth,
        Axis.Y => state.ViewportHeight,
        _ => MathF.Sqrt((state.ViewportWidth * state.ViewportWidth + state.ViewportHeight * state.ViewportHeight) / 2),
    };
}
