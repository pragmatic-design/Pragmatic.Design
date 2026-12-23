using Pragmatic.Imaging.Codecs.Av1.Decoding;

namespace Pragmatic.Imaging.Codecs.Avif;

/// <summary>
///     Decodes an 8-bit AVIF still image to RGBA: the container gives the primary item's AV1 payload, the managed AV1
///     decoder reconstructs and filters the frame, <see cref="AvifYuvToRgb" /> converts it as libavif does, and the
///     clean aperture, rotation and mirror of the container are applied, in that order. An alpha
///     item is not read yet, so the result is opaque; a picture that asks for film grain, or of more than 8 bits, is
///     refused with an <see cref="ImageDecodeException" />.
/// </summary>
internal static class AvifDecoder
{
    public static PixelBuffer Decode(ReadOnlySpan<byte> data)
    {
        var image = AvifContainer.Read(data);
        var decoder = Av1FrameDecoder.Reconstruct(image.Primary.Data(data), Av1SilentObserver.Instance);
        PixelBuffer rgba;
        try
        {
            // libavif applies the grain the stream describes; leaving it out would be a different picture, not a smaller one.
            if (decoder.Frame.FilmGrain.ApplyGrain)
                throw new ImageDecodeException("AVIF: film grain synthesis is not supported yet.");
            rgba = AvifYuvToRgb.Convert(decoder.Decode(), decoder.Sequence, image.Colour);
        }
        finally
        {
            decoder.Release();
        }

        return image.Transform.Apply(rgba);
    }
}
