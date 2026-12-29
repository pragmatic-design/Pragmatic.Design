using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Rendering.Functions;
using Pragmatic.Pdf.Rendering.Transparency;

namespace Pragmatic.Pdf.Rendering;

internal sealed partial class ContentRenderer
{
    // Where painting lands: the page, or the layer of the transparency group being drawn.
    private PixelBuffer _target = target;

    // A transparent layer the size of the page that painting goes through when it blends or shows through a soft mask:
    // drawn into, composited onto the target over the area painted, and cleared there again.
    private PixelBuffer? _scratch;

    /// <summary>What the next painting draws into: the target itself when it lands as drawn, the scratch layer otherwise.</summary>
    private PixelBuffer Canvas()
    {
        if (_state.BlendMode == PdfBlendMode.Normal && _state.SoftMask is null)
            return _target;
        if (_scratch is null)
        {
            _scratch = new PixelBuffer(_target.Width, _target.Height);
            _scratch.Pixels.Clear();
        }

        return _scratch;
    }

    /// <summary>Puts what was painted into the scratch layer, over <paramref name="area" />, onto the target.</summary>
    private void Composite(PixelBuffer canvas, PixelRectangle area)
    {
        if (ReferenceEquals(canvas, _target))
            return;
        Compositing.Composite(_target, canvas, area.Intersect(Page), _state.BlendMode, 1f, _state.SoftMask, clearSource: true);
    }

    private void ReleaseScratch()
    {
        _scratch?.Dispose();
        _scratch = null;
    }

    // BM (§11.6.3): a name, or an array of names to take the first known of.
    private PdfBlendMode? BlendOf(PdfObject? value)
    {
        switch (reader.Resolve(value))
        {
            case PdfName name:
                return BlendNamed(name.Value);
            case PdfArray names:
                for (var i = 0; i < names.Count; i++)
                {
                    if (reader.Resolve(names[i]) is PdfName each && BlendNamed(each.Value) is { } mode)
                        return mode;
                }

                return null;
            default:
                return null;
        }
    }

    private static PdfBlendMode? BlendNamed(string name) => name switch
    {
        "Normal" or "Compatible" => PdfBlendMode.Normal,
        "Multiply" => PdfBlendMode.Multiply,
        "Screen" => PdfBlendMode.Screen,
        "Overlay" => PdfBlendMode.Overlay,
        "Darken" => PdfBlendMode.Darken,
        "Lighten" => PdfBlendMode.Lighten,
        "ColorDodge" => PdfBlendMode.ColorDodge,
        "ColorBurn" => PdfBlendMode.ColorBurn,
        "HardLight" => PdfBlendMode.HardLight,
        "SoftLight" => PdfBlendMode.SoftLight,
        "Difference" => PdfBlendMode.Difference,
        "Exclusion" => PdfBlendMode.Exclusion,
        "Hue" => PdfBlendMode.Hue,
        "Saturation" => PdfBlendMode.Saturation,
        "Color" => PdfBlendMode.Color,
        "Luminosity" => PdfBlendMode.Luminosity,
        _ => null,
    };

    // A form that is a transparency group (§11.6.6) is drawn into a layer of its own and put on the page as a whole, when the
    // whole is what the blend mode, the constant alpha or the soft mask apply to; otherwise its content lands as drawn.
    // ASSUMPTION: every group is drawn as isolated and not knockout; a non-isolated group blending inside with a non-Normal
    // mode sees a transparent backdrop where it should see the page.
    private bool DrawsAsGroup(PdfStream form) =>
        reader.Get<PdfDictionary>(form, "Group") is { } group && reader.Get<PdfName>(group, "S")?.Value == "Transparency"
        && (_state.BlendMode != PdfBlendMode.Normal || _state.FillAlpha < 1 || _state.SoftMask is not null);

    private void DrawGroup(PdfStream form, PdfReference reference, PdfDictionary? resources, int depth)
    {
        using var layer = new PixelBuffer(_target.Width, _target.Height);
        layer.Pixels.Clear();
        var (outer, mode, fillAlpha, strokeAlpha, mask) = (_target, _state.BlendMode, _state.FillAlpha, _state.StrokeAlpha, _state.SoftMask);
        // Inside the group the blend mode, the alphas and the soft mask start over; they apply to the group as a whole.
        (_target, _state.BlendMode, _state.FillAlpha, _state.StrokeAlpha, _state.SoftMask) = (layer, PdfBlendMode.Normal, 1f, 1f, null);
        try
        {
            RunForm(form, reference, resources, depth);
        }
        finally
        {
            (_target, _state.BlendMode, _state.FillAlpha, _state.StrokeAlpha, _state.SoftMask) = (outer, mode, fillAlpha, strokeAlpha, mask);
        }

        Compositing.Composite(_target, layer, Page, mode, fillAlpha, mask, clearSource: false);
    }

    // SMask in an ExtGState (§11.6.5.2): None, or a mask made from a group drawn in the current matrix.
    private void SetSoftMask(PdfObject? value, PdfDictionary? resources)
    {
        switch (reader.Resolve(value))
        {
            case PdfName { Value: "None" }:
                _state.SoftMask = null;
                break;
            case PdfDictionary mask:
                _state.SoftMask = MakeSoftMask(mask, resources);
                break;
        }
    }

    // The group drawn into a layer: for a luminosity mask over its backdrop colour, opaque, the mask being the luminosity
    // of the result; for an alpha mask over nothing, the mask being the alpha. A transfer function then maps each value.
    private SoftMask? MakeSoftMask(PdfDictionary mask, PdfDictionary? resources)
    {
        if (reader.Resolve(mask["G"]) is not PdfStream group)
            return null;
        var luminosity = reader.Get<PdfName>(mask, "S")?.Value == "Luminosity";
        using var layer = new PixelBuffer(_target.Width, _target.Height);
        var pixels = layer.Pixels;
        if (luminosity)
        {
            var backdrop = Backdrop(mask, group, resources);
            for (var i = 0; i < pixels.Length; i += 4)
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (backdrop.R, backdrop.G, backdrop.B, 255);
        }
        else
        {
            pixels.Clear();
        }

        var drawer = new ContentRenderer(reader, layer) { _cells = _cells, _forms = _forms, _interpreted = _interpreted };
        drawer._state.Ctm = drawer._baseCtm = _state.Ctm;
        try
        {
            drawer.RunForm(group, mask["G"] is PdfIndirect indirect ? indirect.Reference : default, resources, 0);
        }
        finally
        {
            _interpreted = drawer._interpreted;
            drawer.ReleaseScratch();
            ClipChain.ReleaseUpTo(drawer._state.Clip, null);
        }

        var transfer = Transfer(mask["TR"]);
        var values = new byte[_target.Width * _target.Height];
        for (var i = 0; i < values.Length; i++)
        {
            var o = i * 4;
            var value = luminosity ? (byte)Math.Clamp((int)(0.3f * pixels[o] + 0.59f * pixels[o + 1] + 0.11f * pixels[o + 2] + 0.5f), 0, 255) : pixels[o + 3];
            values[i] = transfer is null ? value : transfer[value];
        }

        return new SoftMask(values, _target.Width);
    }

    // BC: the backdrop in the group's colour space, black when absent.
    private Rgba Backdrop(PdfDictionary mask, PdfStream group, PdfDictionary? resources)
    {
        var space = reader.Get<PdfDictionary>(group, "Group") is { } attributes
            ? RenderColourSpace.Resolve(reader, attributes["CS"], resources)
            : null;
        var colour = PdfFunctions.Numbers(reader, mask["BC"]);
        if (space is null || space.Kind == RenderColourSpaceKind.Pattern || colour is null || colour.Length < space.Components)
            return new Rgba(0, 0, 0);
        return space.ToRgba(colour);
    }

    // TR: a function of one input to one output, sampled at the 256 values of a mask; Identity or anything else, none.
    private byte[]? Transfer(PdfObject? value)
    {
        if (reader.Resolve(value) is PdfName || PdfFunctions.Load(reader, value) is not { Inputs: 1 } function)
            return null;
        var table = new byte[256];
        Span<float> input = stackalloc float[1];
        Span<float> output = stackalloc float[PdfFunction.MaxArity];
        for (var i = 0; i < table.Length; i++)
        {
            input[0] = i / 255f;
            function.Evaluate(input, output);
            table[i] = (byte)Math.Clamp((int)(output[0] * 255 + 0.5f), 0, 255);
        }

        return table;
    }
}
