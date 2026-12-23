using Pragmatic.Imaging.Codecs.Av1.Decoding;

namespace Pragmatic.Imaging.Codecs.Avif;

/// <summary>
///     Decodes an 8-bit AVIF still image to RGBA: the container gives the primary item's AV1 payload, the managed AV1
///     decoder reconstructs and filters the frame, <see cref="AvifYuvToRgb" /> converts it as libavif does, the alpha
///     item's plane becomes the alpha channel, and the clean aperture, rotation and mirror of the container are applied,
///     in that order. A picture that asks for film grain or has more than 8 bits, an alpha plane in limited range, and
///     colour premultiplied by its alpha are refused with an <see cref="ImageDecodeException" />.
/// </summary>
internal static class AvifDecoder
{
    public static PixelBuffer Decode(ReadOnlySpan<byte> data)
    {
        var image = AvifContainer.Read(data);
        // A prem reference says the colour was multiplied by the alpha: shown as stored it would be darkened, and this
        // decoder does not divide it back, so it says so instead.
        if (image.AlphaPremultiplied)
            throw new ImageDecodeException("AVIF: colour premultiplied by alpha (a prem reference) is not supported yet.");

        var rgba = Colour(image.Primary.Data(data), image.Colour);
        try
        {
            if (image.Alpha is { } alpha)
                AddAlpha(alpha.Data(data), rgba);
        }
        catch
        {
            rgba.Dispose();
            throw;
        }

        return image.Transform.Apply(rgba);
    }

    private static PixelBuffer Colour(ReadOnlySpan<byte> payload, AvifColour colour)
    {
        var decoder = Av1FrameDecoder.Reconstruct(payload, Av1SilentObserver.Instance);
        try
        {
            RefuseGrain(decoder);
            return AvifYuvToRgb.Convert(decoder.Decode(), decoder.Sequence, colour);
        }
        finally
        {
            decoder.Release();
        }
    }

    // The alpha plane is the luma of its own AV1 picture, which AVIF requires to be monochrome; chroma, in a file that has
    // it all the same, is not looked at. AVIF also requires a full-range alpha (AV1 Image File Format 1.2, 4.1): a
    // limited-range one would have to be stretched, and no reference here has one to check a stretch against, so it is
    // refused rather than converted by a formula nothing has confirmed.
    private static void AddAlpha(ReadOnlySpan<byte> payload, PixelBuffer rgba)
    {
        var decoder = Av1FrameDecoder.Reconstruct(payload, Av1SilentObserver.Instance);
        try
        {
            RefuseGrain(decoder);
            if (!decoder.Sequence.ColorRange)
                throw new ImageDecodeException("AVIF: an alpha plane in limited range is not supported yet.");
            var plane = decoder.Decode();
            if (plane.Width[0] != rgba.Width || plane.Height[0] != rgba.Height)
                throw new ImageDecodeException(
                    $"AVIF: the alpha plane is {plane.Width[0]} x {plane.Height[0]}, the image {rgba.Width} x {rgba.Height}.");
            var samples = plane.Samples[0];
            var stride = plane.Stride[0];
            for (var y = 0; y < rgba.Height; y++)
            {
                var row = rgba.Row(y);
                var source = samples.AsSpan(y * stride, rgba.Width);
                for (var x = 0; x < source.Length; x++)
                    row[(x * 4) + 3] = source[x];
            }
        }
        finally
        {
            decoder.Release();
        }
    }

    // libavif applies the grain the stream describes; leaving it out would be a different picture, not a smaller one.
    private static void RefuseGrain(Av1FrameDecoder decoder)
    {
        if (decoder.Frame.FilmGrain.ApplyGrain)
            throw new ImageDecodeException("AVIF: film grain synthesis is not supported yet.");
    }
}
