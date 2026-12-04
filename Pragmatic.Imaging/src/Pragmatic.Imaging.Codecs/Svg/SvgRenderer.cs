using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     Draws a document's elements onto an image, in document order: groups and nested viewports, <c>use</c> and the
///     <c>symbol</c>s it places, the basic shapes and paths, each filled and then stroked, with a colour or a gradient. A
///     group or shape with an opacity below 1 is drawn on a layer of its own and laid over what is beneath, so its parts do
///     not show through each other; so is an element with a clip path or a mask, its layer scaled by them first.
/// </summary>
internal sealed partial class SvgRenderer
{
    // Elements that are drawn only when something refers to them, or not at all.
    private static readonly HashSet<string> NeverDrawn = new(StringComparer.Ordinal)
    {
        "clipPath", "defs", "desc", "filter", "linearGradient", "marker", "mask", "metadata", "pattern", "radialGradient",
        "script", "style", "symbol", "title",
    };

    // The elements a switch may choose: the ones that draw something.
    private static readonly HashSet<string> Graphics = new(StringComparer.Ordinal)
    {
        "a", "circle", "ellipse", "foreignObject", "g", "image", "line", "path", "polygon", "polyline", "rect", "svg",
        "switch", "text", "use",
    };

    private readonly Dictionary<string, SvgElement> _ids = new(StringComparer.Ordinal);
    // The elements a use is drawing right now, so a use that refers to one of them, directly or not, draws nothing.
    private readonly HashSet<SvgElement> _using = [];
    private int _budget;
    private long _layerPixels;

    /// <param name="root">The document.</param>
    /// <param name="budget">How many elements may be drawn, each draw a use makes counted again.</param>
    /// <param name="layerPixels">How many pixels the layers may hold together, each layer counted when it is made.</param>
    public SvgRenderer(SvgElement root, int budget, long layerPixels)
    {
        _budget = budget;
        _layerPixels = layerPixels;
        Index(root);
    }

    public SvgElement? Find(string id) => _ids.GetValueOrDefault(id);

    /// <summary>Draws an element's children, each inheriting from <paramref name="frame" />.</summary>
    public void RenderChildren(SvgFrame frame, SvgState state)
    {
        foreach (var child in frame.Element.Children)
            Render(new SvgFrame(child, frame), state);
    }

    /// <summary>Draws the root: its content in the viewport <paramref name="state" /> already holds, isolated if it has an opacity.</summary>
    public void RenderRoot(SvgFrame root, SvgState state)
    {
        if (Displayed(root) && SvgConditions.Pass(root.Element))
            Effects(root, state, clipped => Group(root, clipped, inner => RenderChildren(root, inner)));
    }

    private void Index(SvgElement element)
    {
        if (element.Id is { Length: > 0 } id)
            _ids.TryAdd(id, element);
        foreach (var child in element.Children)
            Index(child);
    }

    private void Render(SvgFrame frame, SvgState state)
    {
        var element = frame.Element;
        if (NeverDrawn.Contains(element.Name) || !Displayed(frame) || !SvgConditions.Pass(element))
            return;
        if (--_budget < 0)
            throw new ImageDecodeException($"SVG: the file draws more than {SvgDecoder.MaxElementsDrawn} elements.");

        var transform = Transform(frame, state) * state.Transform;
        if (!Invertible(transform))
            return;
        state = state with { Transform = transform };
        Effects(frame, state, drawn => Draw(frame, drawn));
    }

    private void Draw(SvgFrame frame, SvgState state)
    {
        var element = frame.Element;
        switch (element.Name)
        {
            case "g" or "a":
                Group(frame, state, inner => RenderChildren(frame, inner));
                break;
            case "switch":
                Group(frame, state, inner =>
                {
                    foreach (var child in element.Children)
                    {
                        if (Graphics.Contains(child.Name) && SvgConditions.Pass(child))
                        {
                            Render(new SvgFrame(child, frame), inner);
                            break;
                        }
                    }
                });
                break;
            case "svg":
                NestedViewport(frame, state);
                break;
            case "use":
                Use(frame, state);
                break;
            case "rect" or "circle" or "ellipse" or "line" or "polyline" or "polygon" or "path":
                Shape(frame, state);
                break;
        }
    }

    // Opacity below 1 isolates the group: drawn alone on a layer, then laid over the canvas with that opacity. Inside a
    // clip path opacity has no effect.
    private void Group(SvgFrame frame, SvgState state, Action<SvgState> draw)
    {
        var opacity = _clipping ? 1 : Opacity(frame.Value("opacity"));
        if (opacity <= 0)
            return;
        if (opacity >= 1)
        {
            draw(state);
            return;
        }

        var parent = state.Canvas;
        using var layer = Layer(parent);
        try
        {
            draw(state with { Canvas = layer });
            SvgCompositor.Over(parent.Target, layer.Target, opacity);
        }
        finally
        {
            layer.Target.Dispose();
        }
    }

    /// <summary>A transparent layer the size of the canvas, drawn through its clips, counted against the layers' bound.</summary>
    private SvgCanvas Layer(SvgCanvas parent)
    {
        Charge(parent.Target);
        return parent.Layer();
    }

    /// <summary>A transparent image the size of <paramref name="like" />, with no clip, counted against the layers' bound.</summary>
    private PixelBuffer Blank(PixelBuffer like)
    {
        Charge(like);
        var buffer = new PixelBuffer(like.Width, like.Height);
        buffer.Pixels.Clear();
        return buffer;
    }

    private void Charge(PixelBuffer like)
    {
        _layerPixels -= (long)like.Width * like.Height;
        if (_layerPixels < 0)
            throw new ImageDecodeException($"SVG: the file's layers cover more than {SvgDecoder.MaxLayerPixels} pixels.");
    }

    private void NestedViewport(SvgFrame frame, SvgState state)
    {
        var x = Length(frame, state, "x", Axis.X, 0);
        var y = Length(frame, state, "y", Axis.Y, 0);
        var width = Length(frame, state, "width", Axis.X, state.ViewportWidth);
        var height = Length(frame, state, "height", Axis.Y, state.ViewportHeight);
        if (!(width > 0) || !(height > 0))
            return;
        Viewport(frame, frame, state, x, y, width, height);
    }

    /// <summary>
    ///     A viewport at (<paramref name="x" />, <paramref name="y" />) of the given size in the current user units, with the
    ///     <c>viewBox</c> of <paramref name="box" /> fitted into it; <paramref name="content" />'s children drawn there,
    ///     clipped to it unless <c>overflow</c> lets them show.
    /// </summary>
    private void Viewport(SvgFrame box, SvgFrame content, SvgState state, float x, float y, float width, float height)
    {
        var viewBox = SvgViewBox.Parse(box.Attribute("viewBox"));
        var inner = Matrix3x2.CreateTranslation(x, y);
        if (viewBox is { } fitted)
            inner = fitted.Fit(width, height, box.Attribute("preserveAspectRatio")) * inner;

        var canvas = state.Canvas;
        var clips = box.Value("overflow")?.Trim() is not ("visible" or "auto");
        if (clips)
            canvas = canvas.ClippedBy(new VectorPath().AddRectangle(x, y, width, height).Transform(state.Transform), FillRule.NonZero);
        try
        {
            var inside = state with
            {
                Transform = inner * state.Transform,
                Canvas = canvas,
                ViewportWidth = viewBox?.Width ?? width,
                ViewportHeight = viewBox?.Height ?? height,
            };
            Group(content, inside, drawn => RenderChildren(content, drawn));
        }
        finally
        {
            if (clips)
                canvas.Dispose();
        }
    }

    private void Use(SvgFrame frame, SvgState state)
    {
        if (Reference(frame.Attribute("href")) is not { } target || _using.Contains(target) || Contains(target, frame.Element))
            return;
        var x = Length(frame, state, "x", Axis.X, 0);
        var y = Length(frame, state, "y", Axis.Y, 0);
        _using.Add(target);
        try
        {
            Group(frame, state with { Transform = Matrix3x2.CreateTranslation(x, y) * state.Transform }, placed =>
            {
                var referenced = new SvgFrame(target, frame);
                if (target.Name is "symbol" or "svg")
                    Placed(referenced, frame, placed);
                else
                    Render(referenced, placed);
            });
        }
        finally
        {
            _using.Remove(target);
        }
    }

    // A symbol or svg drawn by a use: a viewport at the origin, its size from the use when the use gives one.
    private void Placed(SvgFrame referenced, SvgFrame use, SvgState state)
    {
        if (!Displayed(referenced) || !SvgConditions.Pass(referenced.Element))
            return;
        var width = Length(use.Attribute("width") is not null ? use : referenced, state, "width", Axis.X, state.ViewportWidth);
        var height = Length(use.Attribute("height") is not null ? use : referenced, state, "height", Axis.Y, state.ViewportHeight);
        if (!(width > 0) || !(height > 0))
            return;
        // A symbol's transform is SVG 2's, and the references this renderer is held to are SVG 1.1's, which ignore it.
        if (referenced.Element.Name == "svg")
        {
            var transform = Transform(referenced, state) * state.Transform;
            if (!Invertible(transform))
                return;
            state = state with { Transform = transform };
        }

        var x = Length(referenced, state, "x", Axis.X, 0);
        var y = Length(referenced, state, "y", Axis.Y, 0);
        Viewport(referenced, referenced, state, x, y, width, height);
    }

    private SvgElement? Reference(string? href)
    {
        href = href?.Trim();
        return href is { Length: > 1 } && href[0] == '#' ? Find(href[1..]) : null;
    }

    private static bool Contains(SvgElement ancestor, SvgElement element)
    {
        for (var e = element; e is not null; e = e.Parent)
        {
            if (ReferenceEquals(e, ancestor))
                return true;
        }

        return false;
    }

    private static bool Displayed(SvgFrame frame) =>
        !string.Equals(frame.Element.Specified.GetValueOrDefault("display")?.Trim(), "none", StringComparison.OrdinalIgnoreCase);

    /// <summary>The element's transform, about its <c>transform-origin</c> when it has one.</summary>
    private static Matrix3x2 Transform(SvgFrame frame, SvgState state) =>
        frame.Element.Specified.TryGetValue("transform", out var text) ? AboutOrigin(SvgTransform.Parse(text), frame, state) : Matrix3x2.Identity;

    /// <summary>
    ///     A transform the element gives, such as its <c>transform</c> or a gradient's <c>gradientTransform</c>, about the
    ///     element's <c>transform-origin</c> when it has one.
    /// </summary>
    private static Matrix3x2 AboutOrigin(Matrix3x2 transform, SvgFrame frame, SvgState state)
    {
        if (frame.Element.Specified.TryGetValue("transform-origin", out var originText)
            && Origin(originText, frame, state) is { } origin && origin != Vector2.Zero)
            transform = Matrix3x2.CreateTranslation(-origin) * transform * Matrix3x2.CreateTranslation(origin);
        return transform;
    }

    // One or two of: a keyword, a length, a percentage of the viewport; a lone value is the x one, or the y one for top and bottom.
    private static Vector2? Origin(string text, SvgFrame frame, SvgState state)
    {
        var words = text.Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length is 0 or > 3)
            return null;
        float? x = null;
        float? y = null;
        foreach (var word in words.Take(2))
        {
            switch (word)
            {
                case "left": x = 0; break;
                case "right": x = state.ViewportWidth; break;
                case "top": y = 0; break;
                case "bottom": y = state.ViewportHeight; break;
                case "center":
                    if (x is null)
                        x = state.ViewportWidth / 2;
                    else
                        y = state.ViewportHeight / 2;
                    break;
                default:
                    if (SvgLength.Parse(word) is not { } length)
                        return null;
                    if (x is null)
                        x = length.Resolve(frame.FontSize, state.ViewportWidth, frame.RootFontSize);
                    else
                        y = length.Resolve(frame.FontSize, state.ViewportHeight, frame.RootFontSize);
                    break;
            }
        }

        return new Vector2(x ?? state.ViewportWidth / 2, y ?? state.ViewportHeight / 2);
    }

    private static bool Invertible(Matrix3x2 m)
    {
        var determinant = m.GetDeterminant();
        return MathF.Abs(determinant) > 1e-12f && float.IsFinite(determinant);
    }
}
