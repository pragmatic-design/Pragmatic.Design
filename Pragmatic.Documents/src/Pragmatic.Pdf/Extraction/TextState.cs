namespace Pragmatic.Pdf.Extraction;

/// <summary>The text state that places shown text (ISO 32000-1 §9.3): the text and line matrices, and the parameters q and Q save.</summary>
internal sealed class TextState
{
    public PdfMatrix Tm = PdfMatrix.Identity;
    public PdfMatrix Tlm = PdfMatrix.Identity;
    public FontDecoder? Font;
    public double Size;
    public double CharSpacing;
    public double WordSpacing;
    public double HorizontalScale = 1;
    public double Leading;
    public double Rise;
    public PdfTextRenderingMode RenderingMode;

    /// <summary>The parameters are part of the graphics state, saved by q; the matrices are not, and are copied only to keep one object.</summary>
    public TextState CloneParameters() => new()
    {
        Tm = Tm, Tlm = Tlm, Font = Font, Size = Size, CharSpacing = CharSpacing, WordSpacing = WordSpacing,
        HorizontalScale = HorizontalScale, Leading = Leading, Rise = Rise, RenderingMode = RenderingMode,
    };

    public void RestoreParameters(TextState saved)
    {
        Font = saved.Font;
        Size = saved.Size;
        CharSpacing = saved.CharSpacing;
        WordSpacing = saved.WordSpacing;
        HorizontalScale = saved.HorizontalScale;
        Leading = saved.Leading;
        Rise = saved.Rise;
        RenderingMode = saved.RenderingMode;
    }

    public void NextLine(double tx, double ty)
    {
        Tlm = PdfMatrix.Translation(tx, ty).Multiply(Tlm);
        Tm = Tlm;
    }
}
