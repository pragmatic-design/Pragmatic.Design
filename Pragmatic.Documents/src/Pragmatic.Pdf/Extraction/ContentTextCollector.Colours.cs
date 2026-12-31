using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Rendering;

namespace Pragmatic.Pdf.Extraction;

// The colour operators (§8.6.8): what colour the text is painted with, through the renderer's colour spaces.
internal sealed partial class ContentTextCollector
{
    private const int MaxComponents = 32;

    private PaintState _paint = PaintState.Initial;

    /// <summary><c>g</c>, <c>rg</c>, <c>k</c> and their stroking forms: the space set and the colour given in one operator.</summary>
    private void DeviceColour(bool stroke, RenderColourSpace space, List<PdfObject> operands)
    {
        var colour = Colour(space, operands);
        _paint = stroke ? _paint with { StrokeSpace = space, Stroke = colour } : _paint with { FillSpace = space, Fill = colour };
    }

    /// <summary><c>cs</c> and <c>CS</c>: the space named, at its initial colour; a space that cannot be read is left as it was.</summary>
    private void SetSpace(bool stroke, List<PdfObject> operands, PdfDictionary? resources)
    {
        if (operands.Count == 0 || RenderColourSpace.Resolve(reader, operands[^1], resources) is not { } space)
            return;
        var initial = space.Initial;
        var colour = new PdfColor(initial.R, initial.G, initial.B);
        _paint = stroke ? _paint with { StrokeSpace = space, Stroke = colour } : _paint with { FillSpace = space, Fill = colour };
    }

    /// <summary><c>sc</c>, <c>scn</c> and their stroking forms: the components of the current space; a pattern's name is not a colour.</summary>
    private void SetComponents(bool stroke, List<PdfObject> operands)
    {
        var space = stroke ? _paint.StrokeSpace : _paint.FillSpace;
        if (space.Kind == RenderColourSpaceKind.Pattern)
            return;
        var colour = Colour(space, operands);
        _paint = stroke ? _paint with { Stroke = colour } : _paint with { Fill = colour };
    }

    /// <summary>The colour of the numbers at the end of the operands, as many as the space has components.</summary>
    private static PdfColor Colour(RenderColourSpace space, List<PdfObject> operands)
    {
        var count = Math.Min(space.Components, MaxComponents);
        Span<float> components = stackalloc float[count];
        var start = operands.Count - count;
        for (var i = 0; i < count; i++)
            components[i] = start + i >= 0 && operands[start + i] is PdfNumber number ? (float)number.Value : 0f;
        var rgba = space.ToRgba(components);
        return new PdfColor(rgba.R, rgba.G, rgba.B);
    }
}
