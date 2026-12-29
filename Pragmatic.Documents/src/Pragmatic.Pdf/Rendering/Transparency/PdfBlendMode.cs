namespace Pragmatic.Pdf.Rendering.Transparency;

/// <summary>The blend modes of ISO 32000-1 §11.3.5 (Tables 136 and 137); <c>Compatible</c> reads as <see cref="Normal" />.</summary>
internal enum PdfBlendMode
{
    Normal,
    Multiply,
    Screen,
    Overlay,
    Darken,
    Lighten,
    ColorDodge,
    ColorBurn,
    HardLight,
    SoftLight,
    Difference,
    Exclusion,
    Hue,
    Saturation,
    Color,
    Luminosity,
}
