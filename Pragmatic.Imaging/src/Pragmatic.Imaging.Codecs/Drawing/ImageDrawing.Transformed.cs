using System.Numerics;
using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Codecs.Drawing;

public static partial class ImageDrawing
{
    /// <summary>
    ///     Stroke <paramref name="path" />, given in its own units, as it looks through <paramref name="transform" />: the
    ///     band is worked out in the path's units, with the width, dashes and joins of <paramref name="style" /> in those
    ///     units, and every line of it is then mapped to the image. A scale that differs along the two axes, or a skew,
    ///     makes the band wider one way than the other, as SVG draws a stroke under such a transform.
    /// </summary>
    internal static void StrokeTransformed(PixelBuffer image, VectorPath path, Paint paint, StrokeStyle style, Matrix3x2 transform,
        BlendMode mode = BlendMode.Normal, float opacity = 1f, ClipMask? clip = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(style);
        // The tolerance in the path's units that keeps the mapped lines within CurveTolerance on the image: divided by the
        // most the transform stretches a length.
        var stretch = MaxStretch(transform);
        if (!(stretch > 0) || !float.IsFinite(stretch))
            return;
        var tolerance = CurveTolerance / stretch;
        var scratch = StrokeScratch.Rent();
        try
        {
            var pattern = Pattern(style, scratch);
            if (!Paintable(image, paint, mode, opacity, clip) || path.IsEmpty)
                return;

            var lines = scratch.Lines;
            PathFlattener.Polylines(path, pattern.Length > 0 ? tolerance / 10 : tolerance, lines);
            if (pattern.Length > 0)
                lines = Dasher.Dash(lines, pattern, style.DashOffset, tolerance - tolerance / 10, scratch);
            using var edges = Edges(image, clip);
            Stroker.Stroke(lines, style, tolerance, new TransformingSink(edges, transform), scratch);
            PaintEdges(image, edges, paint, FillRule.NonZero, mode, opacity, clip);
        }
        finally
        {
            scratch.Return();
        }
    }

    // The largest factor by which the transform lengthens a vector: its matrix's largest singular value.
    private static float MaxStretch(Matrix3x2 m)
    {
        var a = m.M11 * m.M11 + m.M12 * m.M12;
        var b = m.M11 * m.M21 + m.M12 * m.M22;
        var c = m.M21 * m.M21 + m.M22 * m.M22;
        var root = MathF.Sqrt((a - c) * (a - c) / 4 + b * b);
        return MathF.Sqrt((a + c) / 2 + root);
    }

    private readonly struct TransformingSink(EdgeList inner, Matrix3x2 transform) : ILineSink
    {
        public void Add(Vector2 from, Vector2 to) => inner.Add(Vector2.Transform(from, transform), Vector2.Transform(to, transform));

        // A transform that flattens nothing keeps a simple contour simple; one that flattens the plane can lay it on itself.
        public void DeclareSimple()
        {
            if (transform.GetDeterminant() != 0)
                inner.DeclareSimple();
        }
    }
}
