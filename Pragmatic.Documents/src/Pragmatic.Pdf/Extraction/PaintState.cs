using Pragmatic.Pdf.Rendering;

namespace Pragmatic.Pdf.Extraction;

/// <summary>The colour spaces and colours text is filled and stroked with: part of the graphics state, saved by q.</summary>
internal readonly record struct PaintState(RenderColourSpace FillSpace, RenderColourSpace StrokeSpace, PdfColor Fill, PdfColor Stroke)
{
    /// <summary>DeviceGray black for both, as every page starts (§8.4.1).</summary>
    public static PaintState Initial { get; } = new(RenderColourSpace.DeviceGray, RenderColourSpace.DeviceGray, PdfColor.Black, PdfColor.Black);
}
