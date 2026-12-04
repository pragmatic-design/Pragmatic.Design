using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

internal sealed partial class SvgRenderer
{
    private static readonly SolidPaint Opaque = new(new Rgba(0, 0, 0, 255));

    // The clip paths and masks being drawn right now: a reference to one of them, from inside it, is ignored.
    private readonly HashSet<SvgElement> _effects = [];

    // True while a clip path's content is drawn: each shape is then its geometry filled with its clip-rule, and nothing else.
    private bool _clipping;

    /// <summary>
    ///     Draws an element through its <c>filter</c>, <c>clip-path</c> and <c>mask</c>, in that order: on a layer of its
    ///     own, the layer replaced by what the filter makes of it, its alpha scaled by the clip and the mask, then laid over
    ///     the canvas. An element with none of them, or whose references name nothing that applies, is drawn as it is; one
    ///     whose filter names no filter is not drawn.
    /// </summary>
    private void Effects(SvgFrame frame, SvgState state, Action<SvgState> draw)
    {
        // Inside a clip path only geometry counts: a filter or a mask changes nothing there.
        var (use, filter) = _clipping ? (FilterUse.None, null) : Filtered(frame);
        if (use == FilterUse.Invalid)
            return;
        var clip = Referenced(frame, "clip-path", "clipPath");
        var mask = _clipping ? null : Referenced(frame, "mask", "mask");
        if (filter is null && clip is null && mask is null)
        {
            draw(state);
            return;
        }

        var parent = state.Canvas;
        // A filtered element is drawn whole, its blur reaching past the clips it is drawn in, which apply after it.
        using var layer = filter is null ? Layer(parent) : new SvgCanvas(Blank(parent.Target), []);
        try
        {
            draw(state with { Canvas = layer });
            if (filter is not null)
            {
                Filter(filter, frame, state, layer.Target);
                if (parent.Mask is { } outer)
                    SvgCoverage.ByMask(layer.Target, outer);
            }

            if (clip is not null)
                Clip(clip, frame, state, layer.Target);
            if (mask is not null)
                Mask(mask, frame, state, layer.Target);
            SvgCompositor.Over(parent.Target, layer.Target, 1);
        }
        finally
        {
            layer.Target.Dispose();
        }
    }

    // The clipPath or mask a property names; null when it says none, names nothing of that kind, or names one being drawn.
    private SvgElement? Referenced(SvgFrame frame, string property, string kind)
    {
        var element = Named(frame.Element, property, kind);
        return element is not null && !_effects.Contains(element) ? element : null;
    }

    /// <summary>Scales <paramref name="target" />'s alpha by the clip path's coverage for the element.</summary>
    private void Clip(SvgElement clip, SvgFrame element, SvgState state, PixelBuffer target)
    {
        var transform = Transform(DocumentFrame(clip), state);
        if (string.Equals(clip.Attribute("clipPathUnits")?.Trim(), "objectBoundingBox", StringComparison.Ordinal))
        {
            if (Bounds(element, state) is not { HasArea: true } box)
            {
                SvgCoverage.None(target);
                return;
            }

            // The clip path's transform is in the element's user units: it comes after the box is laid out.
            transform = box.UnitSquare * transform;
        }

        transform *= state.Transform;
        using var coverage = Blank(target);
        if (Invertible(transform))
        {
            var clipFrame = DocumentFrame(clip);
            var inside = state with { Transform = transform, Canvas = new SvgCanvas(coverage, []) };
            var wasClipping = _clipping;
            _effects.Add(clip);
            _clipping = true;
            try
            {
                foreach (var child in clip.Children)
                {
                    if (ClipChild(child))
                        Render(new SvgFrame(child, clipFrame), inside);
                }

                // A clip path clipped in its turn: its coverage is what both cover. A chain that comes back to this one is
                // cut where it closes, as the references cut it; a mask's is not (Cycles).
                if (Referenced(clipFrame, "clip-path", "clipPath") is { } outer)
                    Clip(outer, element, state, coverage);
            }
            finally
            {
                _clipping = wasClipping;
                _effects.Remove(clip);
            }
        }

        SvgCoverage.ByAlpha(target, coverage);
    }

    // True when the masks that one names on itself, one after another, come back to one being drawn or to themselves: the
    // references then ignore the whole chain, where a clip path's is cut where it closes.
    private bool Cycles(SvgElement effect, string property, string kind)
    {
        var seen = new HashSet<SvgElement>();
        for (var e = effect; e is not null; e = Named(e, property, kind))
        {
            if (_effects.Contains(e) || !seen.Add(e))
                return true;
        }

        return false;
    }

    // The element of the kind a property of this one names, whether or not it is being drawn.
    private SvgElement? Named(SvgElement element, string property, string kind)
    {
        if (!element.Specified.TryGetValue(property, out var text))
            return null;
        text = text.Trim();
        var close = text.IndexOf(')');
        if (!text.StartsWith("url(", StringComparison.OrdinalIgnoreCase) || close < 0)
            return null;
        var reference = text[4..close].Trim().Trim('"', '\'');
        return reference.StartsWith('#') && Find(reference[1..]) is { } found && found.Name == kind ? found : null;
    }

    // What a clip path draws: shapes, text, and a use that places one of them directly.
    private bool ClipChild(SvgElement child) => child.Name switch
    {
        "rect" or "circle" or "ellipse" or "line" or "polyline" or "polygon" or "path" or "text" => true,
        "use" => Reference(child.Attribute("href")) is { Name: "rect" or "circle" or "ellipse" or "line" or "polyline" or "polygon" or "path" or "text" },
        _ => false,
    };

    /// <summary>Scales <paramref name="target" />'s alpha by the mask's coverage for the element: its content's luminance, or alpha.</summary>
    private void Mask(SvgElement mask, SvgFrame element, SvgState state, PixelBuffer target)
    {
        var maskFrame = DocumentFrame(mask);
        var box = Bounds(element, state);
        var regionInBox = !string.Equals(mask.Attribute("maskUnits")?.Trim(), "userSpaceOnUse", StringComparison.Ordinal);
        var contentInBox = string.Equals(mask.Attribute("maskContentUnits")?.Trim(), "objectBoundingBox", StringComparison.Ordinal);
        if ((regionInBox || contentInBox) && box is not { HasArea: true })
        {
            SvgCoverage.None(target);
            return;
        }

        var region = Region(maskFrame, state, regionInBox ? box : null);
        if (region is not { HasArea: true } area)
        {
            SvgCoverage.None(target);
            return;
        }

        var content = (contentInBox ? box!.Value.UnitSquare : Matrix3x2.Identity) * state.Transform;
        using var coverage = Blank(target);
        if (Invertible(content))
        {
            var bounds = new VectorPath().AddRectangle(area.X, area.Y, area.Width, area.Height).Transform(state.Transform);
            using var canvas = new SvgCanvas(coverage, []).ClippedBy(bounds, FillRule.NonZero);
            var inside = state with { Transform = content, Canvas = canvas };
            _effects.Add(mask);
            try
            {
                foreach (var child in mask.Children)
                    Render(new SvgFrame(child, maskFrame), inside);

                // A mask masked in its turn: its content is scaled by the other mask before it is read.
                if (Referenced(maskFrame, "mask", "mask") is { } outer && !Cycles(outer, "mask", "mask"))
                    Mask(outer, element, state, coverage);
            }
            finally
            {
                _effects.Remove(mask);
            }
        }

        if (string.Equals(maskFrame.Element.Specified.GetValueOrDefault("mask-type")?.Trim(), "alpha", StringComparison.Ordinal))
            SvgCoverage.ByAlpha(target, coverage);
        else
            SvgCoverage.ByLuminance(target, coverage,
                string.Equals(maskFrame.Value("color-interpolation")?.Trim(), "linearRGB", StringComparison.Ordinal));
    }

    // The mask's region in the element's user units: its x, y, width and height, fractions of the box when it is given.
    private static SvgBox? Region(SvgFrame mask, SvgState state, SvgBox? box)
    {
        float Read(string name, string fallback, Axis axis)
        {
            var length = SvgLength.Parse(mask.Attribute(name)) ?? SvgLength.Parse(fallback)!.Value;
            if (box is null)
                return length.Resolve(mask.FontSize, PercentBase(state, axis), mask.RootFontSize);
            return length.Unit == SvgUnit.Percent ? length.Value / 100 : length.Resolve(mask.FontSize, 1, mask.RootFontSize);
        }

        var x = Read("x", "-10%", Axis.X);
        var y = Read("y", "-10%", Axis.Y);
        var width = Read("width", "120%", Axis.X);
        var height = Read("height", "120%", Axis.Y);
        if (box is { } b)
            return new SvgBox(b.X + x * b.Width, b.Y + y * b.Height, width * b.Width, height * b.Height);
        return new SvgBox(x, y, width, height);
    }
}
