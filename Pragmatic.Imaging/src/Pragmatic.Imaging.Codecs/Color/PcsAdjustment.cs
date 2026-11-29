namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     What an intent does to the connection space between the source profile and sRGB: XYZ' = scale × XYZ + offset, per
///     channel. The identity for the relative colorimetric intent without black-point compensation; the media white over
///     D50 for the absolute intent; the black-point compensation's scale and offset otherwise.
/// </summary>
internal readonly record struct PcsAdjustment(double ScaleX, double ScaleY, double ScaleZ, double OffsetX, double OffsetY, double OffsetZ)
{
    public static PcsAdjustment Identity { get; } = new(1, 1, 1, 0, 0, 0);

    public bool IsIdentity => this == Identity;

    public void Apply(Span<double> xyz)
    {
        xyz[0] = ScaleX * xyz[0] + OffsetX;
        xyz[1] = ScaleY * xyz[1] + OffsetY;
        xyz[2] = ScaleZ * xyz[2] + OffsetZ;
    }

    /// <summary>
    ///     The matrix and offset that take XYZ through this adjustment and then to linear sRGB: FromXyz × diag(scale) and
    ///     FromXyz × offset.
    /// </summary>
    public (double[] Matrix, double[] Offset) ThenToSrgb()
    {
        var m = SrgbSpace.FromXyz;
        var matrix = Matrix3.Multiply(m, Matrix3.Diagonal(ScaleX, ScaleY, ScaleZ));
        var offset = Matrix3.Times(m, OffsetX, OffsetY, OffsetZ);
        return (matrix, offset);
    }
}
