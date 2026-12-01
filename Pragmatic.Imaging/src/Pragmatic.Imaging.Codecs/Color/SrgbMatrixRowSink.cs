using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     Converts each 8-bit RGBA row to sRGB in place, through the tables <see cref="SrgbConversion.TryConvertRgba8Rows" /> prepared, then
///     passes it on.
/// </summary>
internal sealed class SrgbMatrixRowSink<TShift>(float[][] input, float[] matrix, TShift shift, byte[] output, IRowSink next) : IRowSink
    where TShift : struct, IPcsShift
{
    public void Accept(Span<byte> row)
    {
        SrgbConversion.Convert8(row, 4, input, matrix, shift, output);
        next.Accept(row);
    }
}
