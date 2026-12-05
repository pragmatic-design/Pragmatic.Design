namespace Pragmatic.Imaging.Codecs.Avif;

/// <summary>
///     What an image's <c>colr</c> properties say (ISO/IEC 14496-12, 12.1.5): the CICP code points of an <c>nclx</c> box
///     (ITU-T H.273), an ICC profile from an <c>rICC</c> or <c>prof</c> box, or both, since an image may carry one of each.
/// </summary>
/// <param name="Primaries">The colour primaries code point; 2, unspecified, when no <c>nclx</c> box gives one.</param>
/// <param name="Transfer">The transfer characteristics code point; 2 when unspecified.</param>
/// <param name="Matrix">The matrix coefficients code point; 2 when unspecified.</param>
/// <param name="FullRange">Whether the samples use the full range.</param>
/// <param name="HasCodePoints">Whether an <c>nclx</c> box gave the four values above.</param>
/// <param name="IccProfile">The ICC profile, or null.</param>
internal sealed record AvifColour(int Primaries, int Transfer, int Matrix, bool FullRange, bool HasCodePoints, byte[]? IccProfile)
{
    /// <summary>The <c>nclx</c> payload after the colour type: three 16-bit code points and the range flag.</summary>
    public const int CodePointsLength = 7;

    /// <summary>No <c>colr</c> box at all.</summary>
    public static AvifColour Unspecified { get; } = new(2, 2, 2, false, false, null);

    /// <summary>sRGB as BT.601 YCbCr, full range: what an 8-bit AVIF made from sRGB pixels declares.</summary>
    public static AvifColour Srgb { get; } = new(1, 13, 6, true, true, null);
}
