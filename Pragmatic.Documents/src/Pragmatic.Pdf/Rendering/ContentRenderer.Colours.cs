using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Rendering;

internal sealed partial class ContentRenderer
{
    /// <summary>The colour operators (§8.6.8); false for any other operator.</summary>
    private bool ColourOperator(ReadOnlySpan<byte> op, PdfDictionary? resources)
    {
        switch (op)
        {
            case [(byte)'g']:
                SetDevice(RenderColourSpace.DeviceGray, fill: true);
                return true;
            case [(byte)'G']:
                SetDevice(RenderColourSpace.DeviceGray, fill: false);
                return true;
            case [(byte)'r', (byte)'g']:
                SetDevice(RenderColourSpace.DeviceRgb, fill: true);
                return true;
            case [(byte)'R', (byte)'G']:
                SetDevice(RenderColourSpace.DeviceRgb, fill: false);
                return true;
            case [(byte)'k']:
                SetDevice(RenderColourSpace.DeviceCmyk, fill: true);
                return true;
            case [(byte)'K']:
                SetDevice(RenderColourSpace.DeviceCmyk, fill: false);
                return true;
            case [(byte)'c', (byte)'s']:
                SetSpace(resources, fill: true);
                return true;
            case [(byte)'C', (byte)'S']:
                SetSpace(resources, fill: false);
                return true;
            case [(byte)'s', (byte)'c'] or [(byte)'s', (byte)'c', (byte)'n']:
                SetColour(fill: true);
                return true;
            case [(byte)'S', (byte)'C'] or [(byte)'S', (byte)'C', (byte)'N']:
                SetColour(fill: false);
                return true;
            default:
                return false;
        }
    }

    private void SetDevice(RenderColourSpace space, bool fill)
    {
        if (!Floats(space.Components))
            return;
        var colour = space.ToRgba(_numbers.AsSpan(0, space.Components));
        if (fill)
            (_state.FillSpace, _state.FillColour) = (space, colour);
        else
            (_state.StrokeSpace, _state.StrokeColour) = (space, colour);
    }

    // A space the resources do not name, or one this renderer does not know, is taken as DeviceGray: what follows still
    // draws, in the default colour.
    private void SetSpace(PdfDictionary? resources, bool fill)
    {
        if (_operands.Count == 0 || _operands[^1] is not PdfName)
            return;
        var space = RenderColourSpace.Resolve(reader, _operands[^1], resources) ?? RenderColourSpace.DeviceGray;
        if (fill)
            (_state.FillSpace, _state.FillColour) = (space, space.Initial);
        else
            (_state.StrokeSpace, _state.StrokeColour) = (space, space.Initial);
    }

    // The components of the current space; a pattern's name, last, is read past, since patterns are not drawn.
    private void SetColour(bool fill)
    {
        var space = fill ? _state.FillSpace : _state.StrokeSpace;
        if (space.Kind == RenderColourSpaceKind.Pattern || !Floats(space.Components))
            return;
        var colour = space.ToRgba(_numbers.AsSpan(0, space.Components));
        if (fill)
            _state.FillColour = colour;
        else
            _state.StrokeColour = colour;
    }

    // The entries of an ExtGState (§8.4.5) for lines and constant alpha; blend modes, soft masks and fonts are not read.
    private void ExtendedState(PdfDictionary? resources, string name)
    {
        if (reader.Get<PdfDictionary>(resources, "ExtGState") is not { } states || reader.Resolve(states[name]) is not PdfDictionary state)
            return;
        if (Number(state, "LW") is { } width)
            _state.LineWidth = Math.Abs(width);
        if (Number(state, "LC") is { } cap)
            _state.Cap = CapOf(cap);
        if (Number(state, "LJ") is { } join)
            _state.Join = JoinOf(join);
        if (Number(state, "ML") is { } miter)
            _state.MiterLimit = Math.Max(1f, miter);
        if (Number(state, "CA") is { } strokeAlpha)
            _state.StrokeAlpha = Math.Clamp(strokeAlpha, 0f, 1f);
        if (Number(state, "ca") is { } fillAlpha)
            _state.FillAlpha = Math.Clamp(fillAlpha, 0f, 1f);
        if (reader.Resolve(state["D"]) is PdfArray { Count: 2 } dash && reader.Resolve(dash[0]) is PdfArray dashes
            && reader.Resolve(dash[1]) is PdfNumber phase)
            SetDashes(dashes, phase.Value);
    }

    private float? Number(PdfDictionary dictionary, string key) =>
        reader.Resolve(dictionary[key]) is PdfNumber number && float.IsFinite((float)number.Value) ? (float)number.Value : null;
}
