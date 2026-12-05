using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     Converts each 8-bit RGBA row to sRGB in place, through the transform <see cref="SrgbConversion.TryConvertRgba8Rows" /> prepared, then
///     passes it on.
/// </summary>
internal sealed class SrgbMatrixRowSink(SrgbMatrixTransform8 transform, IRowSink next) : IRowSink
{
    public void Accept(Span<byte> row)
    {
        transform.Apply(row, 4);
        next.Accept(row);
    }
}
