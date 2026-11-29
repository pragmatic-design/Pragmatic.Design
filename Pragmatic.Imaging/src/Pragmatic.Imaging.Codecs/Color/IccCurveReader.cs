using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     Reads a curveType (<c>curv</c>: none, a u8Fixed8 gamma, or a table of u16) or a parametricCurveType (<c>para</c>),
///     standing alone as a tag or one of a set inside a <c>mAB</c> tag, where the next curve starts after this one's bytes.
/// </summary>
internal static class IccCurveReader
{
    /// <param name="bytes">The curve's bytes, from its type signature; may run on past it.</param>
    /// <param name="length">The bytes the curve takes, without the padding to four bytes that may follow it.</param>
    /// <exception cref="ImageDecodeException">Not a curve, or shorter than it says.</exception>
    public static IccCurve Read(ReadOnlySpan<byte> bytes, out int length)
    {
        if (bytes.Length < 12)
            throw new ImageDecodeException("An ICC curve is shorter than its header.");
        if (bytes.StartsWith("curv"u8))
        {
            var count = BinaryPrimitives.ReadUInt32BigEndian(bytes[8..]);
            if (count > (uint)(bytes.Length - 12) / 2)
                throw new ImageDecodeException($"An ICC curve lists {count} entries, more than its tag holds.");
            length = 12 + (int)count * 2;
            if (count == 0)
                return IccCurve.Identity;
            if (count == 1)
                return IccCurve.Gamma(BinaryPrimitives.ReadUInt16BigEndian(bytes[12..]) / 256f);
            var samples = new float[count];
            for (var i = 0; i < count; i++)
                samples[i] = BinaryPrimitives.ReadUInt16BigEndian(bytes[(12 + i * 2)..]) / 65535f;
            return IccCurve.Table(samples);
        }

        if (bytes.StartsWith("para"u8))
        {
            int function = BinaryPrimitives.ReadUInt16BigEndian(bytes[8..]);
            int[] counts = [1, 3, 4, 5, 7];
            if (function > 4)
                throw new ImageDecodeException($"An ICC parametric curve names function {function}; ICC defines 0 to 4.");
            var parameters = new float[counts[function]];
            if (bytes.Length < 12 + parameters.Length * 4)
                throw new ImageDecodeException("An ICC parametric curve is shorter than its parameters.");
            for (var i = 0; i < parameters.Length; i++)
                parameters[i] = BinaryPrimitives.ReadInt32BigEndian(bytes[(12 + i * 4)..]) / 65536f;
            length = 12 + parameters.Length * 4;
            return IccCurve.Parametric(function, parameters);
        }

        throw new ImageDecodeException($"An ICC tone curve of type '{System.Text.Encoding.ASCII.GetString(bytes[..4])}' is not one of 'curv' or 'para'.");
    }
}
