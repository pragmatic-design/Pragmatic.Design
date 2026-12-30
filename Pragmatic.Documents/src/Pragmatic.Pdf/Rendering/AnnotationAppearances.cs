using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Forms;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering;

/// <summary>
///     Draws a page's annotations, form fields' widgets among them, from their normal appearance streams (ISO 32000-1
///     §12.5.5), in the order the page lists them, over its content. An annotation is left out when it is hidden or not for
///     view (§12.5.3), when optional content hides it or its appearance, when it is a pop-up (which a viewer opens, not the
///     page), and when it has no appearance for its current state. An appearance a reader would make up from the field's
///     value is not made up here: a file that needs one says so with <c>/NeedAppearances</c>, and is drawn as it stands.
/// </summary>
internal static class AnnotationAppearances
{
    public static void Draw(PdfDocumentReader reader, PdfPage page, PixelBuffer image, Matrix3x2 pageMatrix)
    {
        if (reader.Get<PdfArray>(page.Dictionary, "Annots") is not { Count: > 0 } annotations)
            return;
        var optional = OptionalContent.Of(reader);
        for (var i = 0; i < annotations.Count; i++)
        {
            reader.Budget.CheckTime();
            if (reader.Resolve(annotations[i]) is not PdfDictionary annotation || !Shown(reader, annotation, optional)
                || NormalAppearance(reader, annotation) is not { } appearance
                || reader.Resolve(appearance) is not PdfStream stream
                || optional.Hides(stream["OC"])
                || Rectangle(reader, annotation) is not { } rect)
                continue;
            var reference = appearance is PdfIndirect indirect ? indirect.Reference : default;
            new ContentRenderer(reader, image).RenderAppearance(stream, reference, Placement(reader, stream, rect) * pageMatrix);
        }
    }

    private static bool Shown(PdfDocumentReader reader, PdfDictionary annotation, OptionalContent optional)
    {
        var flags = reader.Get<PdfNumber>(annotation, "F") is { } f && double.IsFinite(f.Value) ? (int)Math.Clamp(f.Value, 0, int.MaxValue) : 0;
        return (flags & (FieldFlags.AnnotationHidden | FieldFlags.AnnotationNoView)) == 0
               && reader.Get<PdfName>(annotation, "Subtype")?.Value != "Popup"
               && !optional.Hides(annotation["OC"]);
    }

    /// <summary>The normal appearance: the stream, or the stream of the state <c>/AS</c> names.</summary>
    private static PdfObject? NormalAppearance(PdfDocumentReader reader, PdfDictionary annotation)
    {
        var normal = reader.Get<PdfDictionary>(annotation, "AP")?["N"];
        return reader.Resolve(normal) switch
        {
            PdfStream => normal,
            PdfDictionary states when reader.Get<PdfName>(annotation, "AS")?.Value is { } state => states[state],
            _ => null,
        };
    }

    // The annotation's rectangle as its lower-left and upper-right corners; null when it is not four numbers or is empty.
    private static Vector4? Rectangle(PdfDocumentReader reader, PdfDictionary annotation)
    {
        if (reader.Get<PdfArray>(annotation, "Rect") is not { Count: 4 } array || Numbers(reader, array) is not { } v)
            return null;
        var rect = new Vector4(MathF.Min(v.X, v.Z), MathF.Min(v.Y, v.W), MathF.Max(v.X, v.Z), MathF.Max(v.Y, v.W));
        return rect.Z > rect.X && rect.W > rect.Y ? rect : null;
    }

    /// <summary>
    ///     The matrix A of §12.5.5: the form's bounding box, through its matrix, has a smallest enclosing box, and A maps that box
    ///     onto the annotation's rectangle. The form's own matrix is applied when the form is drawn.
    /// </summary>
    private static Matrix3x2 Placement(PdfDocumentReader reader, PdfStream form, Vector4 rect)
    {
        var box = reader.Get<PdfArray>(form, "BBox") is { Count: 4 } b && Numbers(reader, b) is { } v ? v : new Vector4(0, 0, rect.Z - rect.X, rect.W - rect.Y);
        var matrix = Matrix3x2.Identity;
        if (reader.Get<PdfArray>(form, "Matrix") is { Count: 6 } m && Numbers(reader, m) is { } first && Numbers(reader, m, 2) is { } last)
            matrix = new Matrix3x2(first.X, first.Y, first.Z, first.W, last.Z, last.W);

        var x0 = float.MaxValue;
        var y0 = float.MaxValue;
        var x1 = float.MinValue;
        var y1 = float.MinValue;
        Span<Vector2> corners = [new(box.X, box.Y), new(box.Z, box.Y), new(box.X, box.W), new(box.Z, box.W)];
        foreach (var corner in corners)
        {
            var p = Vector2.Transform(corner, matrix);
            (x0, y0, x1, y1) = (MathF.Min(x0, p.X), MathF.Min(y0, p.Y), MathF.Max(x1, p.X), MathF.Max(y1, p.Y));
        }

        var sx = x1 - x0 > 1e-6f ? (rect.Z - rect.X) / (x1 - x0) : 1f;
        var sy = y1 - y0 > 1e-6f ? (rect.W - rect.Y) / (y1 - y0) : 1f;
        return new Matrix3x2(sx, 0, 0, sy, rect.X - x0 * sx, rect.Y - y0 * sy);
    }

    // Four finite numbers of the array from index start; null when one is not.
    private static Vector4? Numbers(PdfDocumentReader reader, PdfArray array, int start = 0)
    {
        Span<float> v = stackalloc float[4];
        for (var i = 0; i < 4; i++)
        {
            if (reader.Resolve(array[start + i]) is not PdfNumber n || !float.IsFinite((float)n.Value))
                return null;
            v[i] = (float)n.Value;
        }

        return new Vector4(v[0], v[1], v[2], v[3]);
    }
}
