using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering;

internal sealed partial class ContentRenderer
{
    private void DrawXObject(PdfDictionary? resources, string name, int depth)
    {
        if (reader.Get<PdfDictionary>(resources, "XObject") is not { } xobjects || reader.Resolve(xobjects[name]) is not PdfStream stream
            || HiddenXObject(stream))
            return;
        switch (reader.Get<PdfName>(stream, "Subtype")?.Value)
        {
            case "Image":
                DrawImage(stream, resources);
                break;
            case "Form":
                DrawForm(stream, xobjects[name] is PdfIndirect indirect ? indirect.Reference : default, resources, depth);
                break;
        }
    }

    // An image fills the unit square of user space (§8.9.4): its first row at the top, y = 1, its last at y = 0.
    private void DrawImage(PdfStream image, PdfDictionary? resources)
    {
        if (Hidden)
            return;
        var square = _state.Ctm;
        var determinant = square.GetDeterminant();
        if (determinant == 0 || !float.IsFinite(determinant))
            return;
        using var pixels = RenderImage.Decode(reader, image, resources, _state.FillColour);
        if (pixels is null)
            return;

        var toSquare = new Matrix3x2(1f / pixels.Width, 0, 0, -1f / pixels.Height, 0, 1);
        var toDevice = toSquare * square;
        // Without /Interpolate a magnified image shows its samples as blocks (§8.9.5.3); one drawn smaller than its samples
        // is mixed all the same, since taking one sample in several would drop detail at random.
        var smooth = reader.Resolve(image["Interpolate"]) is PdfBoolean { Value: true } || MathF.Abs(toDevice.GetDeterminant()) < 1f;
        var placed = new VectorPath().AddRectangle(0, 0, 1, 1);
        var device = new VectorPath();
        device.Append(placed, square);
        var canvas = Canvas();
        ImageDrawing.Fill(canvas, device, new ImageSample(pixels, toDevice, smooth), opacity: _state.FillAlpha, clip: Clip);
        Composite(canvas, Area(device, 1f));
    }

    private void DrawForm(PdfStream form, PdfReference reference, PdfDictionary? resources, int depth)
    {
        if (DrawsAsGroup(form))
            DrawGroup(form, reference, resources, depth);
        else
            RunForm(form, reference, resources, depth);
    }

    // A form is drawn as if its content stood between q and Q (§8.10.1), through its matrix, clipped to its bounding box.
    private void RunForm(PdfStream form, PdfReference reference, PdfDictionary? resources, int depth)
    {
        if (depth >= MaxFormDepth)
            return;
        if (reference != default && !_forms.Add(reference))
            return; // a form drawing itself, directly or through another
        var saved = _state.Clone();
        var (path, baseCtm) = (_path, _baseCtm);
        try
        {
            if (MatrixOf(form) is { } matrix)
                _state.Ctm = matrix * _state.Ctm;
            _baseCtm = _state.Ctm;
            if (reader.Get<PdfArray>(form, "BBox") is { Count: 4 } box && Corners(box) is { } c)
            {
                var bounds = new VectorPath().AddRectangle(c.X, c.Y, c.Z - c.X, c.W - c.Y);
                _state.Clip = new ClipChain(_state.Clip, DevicePath(bounds), FillRule.NonZero, _target.Width, _target.Height);
            }

            _path = new VectorPath();
            Run(form.Decode(), reader.Get<PdfDictionary>(form, "Resources") ?? resources, depth + 1);
        }
        finally
        {
            Restore(saved);
            (_path, _baseCtm) = (path, baseCtm);
            if (reference != default)
                _forms.Remove(reference);
        }
    }

    private Matrix3x2? MatrixOf(PdfDictionary form)
    {
        if (reader.Get<PdfArray>(form, "Matrix") is not { Count: 6 } array)
            return null;
        Span<float> v = stackalloc float[6];
        for (var i = 0; i < 6; i++)
        {
            if (reader.Resolve(array[i]) is not PdfNumber n || !float.IsFinite((float)n.Value))
                return null;
            v[i] = (float)n.Value;
        }

        return new Matrix3x2(v[0], v[1], v[2], v[3], v[4], v[5]);
    }

    // The box as its lower-left and upper-right corners, in either order in the file.
    private Vector4? Corners(PdfArray box)
    {
        Span<float> v = stackalloc float[4];
        for (var i = 0; i < 4; i++)
        {
            if (reader.Resolve(box[i]) is not PdfNumber n || !float.IsFinite((float)n.Value))
                return null;
            v[i] = (float)n.Value;
        }

        return new Vector4(Math.Min(v[0], v[2]), Math.Min(v[1], v[3]), Math.Max(v[0], v[2]), Math.Max(v[1], v[3]));
    }

    /// <summary>An inline image, from after <c>BI</c>, drawn; returns the position after its <c>EI</c>.</summary>
    private int InlineImage(ReadOnlyMemory<byte> content, int position, PdfDictionary? resources)
    {
        var after = InlineImageReader.Read(reader, content, position, resources, out var image);
        if (image is not null)
            DrawImage(image, resources);
        return after;
    }
}
