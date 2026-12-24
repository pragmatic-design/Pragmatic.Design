namespace Pragmatic.Pdf.Objects;

/// <summary>An indirect object's identity: its number and generation, as written in <c>12 0 R</c>.</summary>
public readonly record struct PdfReference(int Number, int Generation = 0)
{
    public override string ToString() => $"{Number} {Generation} R";
}
