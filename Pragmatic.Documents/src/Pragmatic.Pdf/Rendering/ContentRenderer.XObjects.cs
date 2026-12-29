using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering;

internal sealed partial class ContentRenderer
{
    // The abbreviations an inline image's dictionary may use (§8.9.7, Table 93), and the keys they stand for.
    private static readonly Dictionary<string, string> InlineKeys = new(StringComparer.Ordinal)
    {
        ["BPC"] = "BitsPerComponent",
        ["CS"] = "ColorSpace",
        ["D"] = "Decode",
        ["DP"] = "DecodeParms",
        ["F"] = "Filter",
        ["H"] = "Height",
        ["IM"] = "ImageMask",
        ["I"] = "Interpolate",
        ["W"] = "Width",
    };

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

    /// <summary>
    ///     An inline image, from after <c>BI</c>: its dictionary up to <c>ID</c>, one whitespace, then its data. Unencoded data
    ///     is as long as the samples need; encoded data runs to an <c>EI</c> standing alone. Returns the position after
    ///     <c>EI</c>.
    /// </summary>
    private int InlineImage(ReadOnlySpan<byte> data, ReadOnlyMemory<byte> content, int position, PdfDictionary? resources)
    {
        var parser = new PdfObjectParser(content, reader);
        var dictionary = new PdfDictionary();
        while (true)
        {
            var lexer = new PdfLexer(data, position);
            var token = lexer.Next();
            if (token.Kind == PdfTokenKind.EndOfInput)
                return data.Length;
            if (lexer.KeywordIs(token, "ID"u8))
            {
                position = lexer.Position + 1; // the single whitespace after ID
                break;
            }

            var key = parser.Parse(ref position);
            if (key is not PdfName name)
                continue;
            var value = parser.Parse(ref position);
            dictionary.Set(InlineKeys.GetValueOrDefault(name.Value, name.Value), value);
        }

        if (position >= data.Length)
            return data.Length;
        var length = dictionary["Filter"] is null ? UnencodedLength(dictionary, resources) : -1;
        int end;
        int after;
        if (length >= 0 && position + length <= data.Length)
        {
            end = position + length;
            after = AfterEndImage(data, end);
        }
        else
        {
            end = EndImage(data, position);
            after = Math.Min(end + 2, data.Length);
        }

        var image = new PdfStream(dictionary, content[position..end], reader);
        DrawImage(image, resources);
        return after;
    }

    // The bytes the samples of an unencoded inline image take; -1 when its space or size cannot say.
    private int UnencodedLength(PdfDictionary dictionary, PdfDictionary? resources)
    {
        var width = dictionary["Width"] is PdfNumber w ? (long)w.Value : 0;
        var height = dictionary["Height"] is PdfNumber h ? (long)h.Value : 0;
        var mask = dictionary["ImageMask"] is PdfBoolean { Value: true };
        var bits = mask ? 1 : dictionary["BitsPerComponent"] is PdfNumber b ? (long)b.Value : 8;
        var components = mask ? 1 : RenderColourSpace.Resolve(reader, dictionary["ColorSpace"], resources)?.Components ?? 0;
        if (width <= 0 || height <= 0 || bits <= 0 || components <= 0)
            return -1;
        var length = (width * components * bits + 7) / 8 * height;
        return length <= int.MaxValue ? (int)length : -1;
    }

    // Past the whitespace after the data and the EI that should follow; where the data ended if it does not.
    private static int AfterEndImage(ReadOnlySpan<byte> data, int end)
    {
        var at = end;
        while (at < data.Length && PdfLexer.IsWhitespace(data[at]))
            at++;
        return at + 1 < data.Length && data[at] == (byte)'E' && data[at + 1] == (byte)'I' ? at + 2 : end;
    }

    // Where an EI standing alone starts: whitespace before it, whitespace, a delimiter or the end after it.
    private static int EndImage(ReadOnlySpan<byte> data, int from)
    {
        for (var at = Math.Max(from, 1); at + 1 < data.Length; at++)
        {
            if (data[at] == (byte)'E' && data[at + 1] == (byte)'I' && PdfLexer.IsWhitespace(data[at - 1])
                && (at + 2 >= data.Length || PdfLexer.IsWhitespace(data[at + 2]) || PdfLexer.IsDelimiter(data[at + 2])))
                return at;
        }

        return data.Length;
    }
}
