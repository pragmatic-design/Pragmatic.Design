namespace Pragmatic.Pdf.Rendering.Transparency;

/// <summary>
///     A soft mask (ISO 32000-1 §11.6.5) over the page: how much of what is painted shows at each pixel, 0 none to 255 all,
///     made once when the ExtGState that sets it is applied.
/// </summary>
internal sealed class SoftMask(byte[] values, int width)
{
    public ReadOnlySpan<byte> Row(int y) => values.AsSpan(y * width, width);
}
