namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     The matrix/TRC model of an RGB profile: each channel through its tone curve to a linear value, then the three
///     linear values through the colorant matrix to XYZ in the D50 connection space.
/// </summary>
/// <param name="Colorants">
///     The red, green and blue colorants' XYZ, nine numbers, red first: the columns of the RGB-to-XYZ matrix.
/// </param>
/// <param name="Red">The red channel's tone curve, device value to linear.</param>
/// <param name="Green">The green channel's tone curve.</param>
/// <param name="Blue">The blue channel's tone curve.</param>
public sealed record IccMatrixShaper(float[] Colorants, IccCurve Red, IccCurve Green, IccCurve Blue)
{
    /// <summary>The RGB-to-XYZ matrix, row-major: X = m[0] R + m[1] G + m[2] B, and on.</summary>
    public float[] ToXyz() =>
    [
        Colorants[0], Colorants[3], Colorants[6],
        Colorants[1], Colorants[4], Colorants[7],
        Colorants[2], Colorants[5], Colorants[8],
    ];
}
