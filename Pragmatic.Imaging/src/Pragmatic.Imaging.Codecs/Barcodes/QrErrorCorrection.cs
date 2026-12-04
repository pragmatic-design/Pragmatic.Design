namespace Pragmatic.Imaging.Codecs.Barcodes;

/// <summary>
///     How much of a QR code may be lost and still be read (ISO/IEC 18004): about 7% of its codewords at
///     <see cref="L" />, 15% at <see cref="M" />, 25% at <see cref="Q" /> and 30% at <see cref="H" />. A higher level
///     takes a larger symbol for the same text.
/// </summary>
public enum QrErrorCorrection
{
    L,
    M,
    Q,
    H,
}
