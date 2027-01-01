namespace Pragmatic.Pdf.Extraction;

/// <summary>A PDF transformation matrix [a b c d e f] (ISO 32000-1 §8.3.4), in the row-vector convention the standard uses.</summary>
internal readonly record struct PdfMatrix(double A, double B, double C, double D, double E, double F)
{
    public static readonly PdfMatrix Identity = new(1, 0, 0, 1, 0, 0);

    public double Determinant => A * D - B * C;

    /// <summary>This matrix followed by <paramref name="other" /> (this × other).</summary>
    public PdfMatrix Multiply(in PdfMatrix other) => new(
        A * other.A + B * other.C,
        A * other.B + B * other.D,
        C * other.A + D * other.C,
        C * other.B + D * other.D,
        E * other.A + F * other.C + other.E,
        E * other.B + F * other.D + other.F);

    public (double X, double Y) Apply(double x, double y) => (A * x + C * y + E, B * x + D * y + F);

    public static PdfMatrix Translation(double x, double y) => new(1, 0, 0, 1, x, y);

    /// <summary>The matrix that undoes this one; false for one that flattens the plane, which has none.</summary>
    public bool TryInvert(out PdfMatrix inverse)
    {
        var determinant = Determinant;
        if (Math.Abs(determinant) < 1e-12 || !double.IsFinite(determinant))
        {
            inverse = Identity;
            return false;
        }

        inverse = new PdfMatrix(
            D / determinant, -B / determinant, -C / determinant, A / determinant,
            (C * F - D * E) / determinant, (B * E - A * F) / determinant);
        return true;
    }
}
