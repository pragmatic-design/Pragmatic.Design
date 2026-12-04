using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Codecs.Svg;

internal sealed partial class SvgRenderer
{
    /// <summary>
    ///     The element's object bounding box in its own user units, those its transform leads into: a shape's geometry, a
    ///     group's or a use's the union of what they draw, each child's mapped by its transform. Null when it draws no
    ///     geometry.
    /// </summary>
    private SvgBox? Bounds(SvgFrame frame, SvgState state) => Bounds(frame, state, Matrix3x2.Identity);

    private SvgBox? Bounds(SvgFrame frame, SvgState state, Matrix3x2 toBox)
    {
        var element = frame.Element;
        switch (element.Name)
        {
            case "rect" or "circle" or "ellipse" or "line" or "polyline" or "polygon" or "path":
                return Outline(frame, state) is { } outline ? SvgBox.Of(outline, toBox) : null;
            case "text":
                return TextCharacters(frame, state) is { Count: > 0 } characters
                    ? SvgBox.Of(TextOutline(characters, 0, characters.Count), toBox)
                    : null;
            case "image":
            {
                using var picture = Embedded(frame);
                return picture is not null && ImageViewport(frame, state, picture) is { } viewport
                    ? SvgBox.Of(new VectorPath().AddRectangle(viewport.X, viewport.Y, viewport.Width, viewport.Height), toBox)
                    : null;
            }

            case "tspan":
            {
                // A tspan has no box of its own: what refers to its box takes the text's.
                var text = frame.Parent;
                while (text is not null && text.Element.Name != "text")
                    text = text.Parent;
                return text is null ? null : Bounds(text, state, toBox);
            }

            case "g" or "a" or "switch":
            {
                SvgBox? box = null;
                foreach (var child in element.Children)
                {
                    var childFrame = new SvgFrame(child, frame);
                    if (NeverDrawn.Contains(child.Name) || !Displayed(childFrame))
                        continue;
                    box = SvgBox.Union(box, Bounds(childFrame, state, Transform(childFrame, state) * toBox));
                }

                return box;
            }

            case "use":
            {
                if (Reference(frame.Attribute("href")) is not { } target || _using.Contains(target) || Contains(target, element))
                    return null;
                var placed = Matrix3x2.CreateTranslation(Length(frame, state, "x", Axis.X, 0), Length(frame, state, "y", Axis.Y, 0)) * toBox;
                var referenced = new SvgFrame(target, frame);
                _using.Add(target);
                try
                {
                    return Bounds(referenced, state, Transform(referenced, state) * placed);
                }
                finally
                {
                    _using.Remove(target);
                }
            }

            default:
                return null;
        }
    }
}
