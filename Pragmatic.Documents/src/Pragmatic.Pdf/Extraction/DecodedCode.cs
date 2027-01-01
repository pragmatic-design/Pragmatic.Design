namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     One character code as shown: its text (empty when unknown), its advance in text space units (already divided by
///     1000, or through the Type 3 font matrix), and whether it is the single-byte code 32 that word spacing applies to.
///     Shown by a font in vertical writing, it also carries the vertical advance (negative: down) and the position vector
///     from its horizontal origin to its vertical one, in ems.
/// </summary>
internal readonly record struct DecodedCode(string Text, double Width, bool IsWordSpace)
{
    /// <summary>The bytes of the shown string the code took: one for a simple font, one to four through a CMap.</summary>
    public int Length { get; init; } = 1;

    public bool Vertical { get; init; }

    public double VerticalAdvance { get; init; }

    public double VerticalOriginX { get; init; }

    public double VerticalOriginY { get; init; }
}
