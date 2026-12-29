namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     What the SIZ marker says of one component (T.800 A.5.1): its precision in bits, whether its samples are signed,
///     and its subsampling on the reference grid.
/// </summary>
internal readonly record struct Jpeg2000ComponentInfo(int Precision, bool IsSigned, int Dx, int Dy);
