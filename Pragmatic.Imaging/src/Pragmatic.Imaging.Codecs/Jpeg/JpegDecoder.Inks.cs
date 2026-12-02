using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Jpeg;

public static partial class JpegDecoder
{
    /// <summary>Whether the frame has four components, CMYK or YCCK, from the frame header alone.</summary>
    internal static bool HasFourComponents(ReadOnlySpan<byte> encoded)
    {
        var segment = FindFrameHeader(encoded, out _);
        return segment.Length >= 6 && segment[5] == 4;
    }

    /// <summary>
    ///     Decodes a four-component image to its inks instead of colours: C, M, Y and K of each pixel, 0 (none) to 255, in the four
    ///     bytes of an RGBA pixel, for a CMYK profile to make colours of (<see cref="Color.SrgbCmykConversion" />). The buffer is not an
    ///     image until then.
    /// </summary>
    /// <exception cref="ImageDecodeException">The frame does not have four components, or the file is not a JPEG this decoder reads.</exception>
    internal static PixelBuffer DecodeInks(ReadOnlyMemory<byte> encoded, JpegScale scale)
    {
        if (scale is not (JpegScale.Full or JpegScale.Half or JpegScale.Quarter or JpegScale.Eighth))
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale is 1, 1/2, 1/4 or 1/8.");

        var rented = new List<byte[]>();
        var rentedCoefficients = new List<short[]>();
        PixelBuffer? output = null;
        try
        {
            var whole = new WholePlanes();
            var frame = DecodeFrame(encoded.Span, scale, ArrayPool<byte>.Shared, rented, rentedCoefficients, ref whole);
            if (frame.Components.Length != 4)
                throw new ImageDecodeException($"A JPEG of {frame.Components.Length} components has no inks.");
            output = new PixelBuffer(frame.OutputWidth, frame.OutputHeight);
            JpegColorConverter.ToInks(frame, output);
            return output;
        }
        catch
        {
            output?.Dispose();
            throw;
        }
        finally
        {
            Return(ArrayPool<byte>.Shared, rented, rentedCoefficients);
        }
    }
}
