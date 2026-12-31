namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     A piece of shown text in user space: where its baseline starts and ends, how large the font is there, and what the
///     positioned extraction keeps of it — the vectors from the baseline to the ascender and to the descender lines, the
///     font's name, the colour and the rendering mode.
/// </summary>
internal readonly record struct PositionedText(string Text, double StartX, double StartY, double EndX, double EndY, double Size, bool IsWordSpace)
{
    public double AscentX { get; init; }

    public double AscentY { get; init; }

    public double DescentX { get; init; }

    public double DescentY { get; init; }

    public string FontName { get; init; } = "";

    public PdfColor Color { get; init; }

    public PdfTextRenderingMode Mode { get; init; }

    public bool Vertical { get; init; }
}
