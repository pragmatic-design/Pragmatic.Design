using ImageMagick;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Avif;
using Pragmatic.Imaging.Engine;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The managed AVIF container against the two independent ends it meets: the files the native encoder (ravif, through
///     the image crate) writes, which it must read, and ImageMagick with libheif, which must open the files it writes.
/// </summary>
public class TheAvifContainerIsReadAndWrittenTests
{
    [NativeRequiredFact]
    public void A_file_the_native_encoder_wrote_is_read()
    {
        var file = NativeAvif(64, 48, alpha: false);

        var image = AvifContainer.Read(file);

        image.Width.Should().Be(64);
        image.Height.Should().Be(48);
        image.Configuration.BitDepth.Should().Be(8);
        image.BitDepth.Should().Be(8);
        image.Primary.Type.Should().Be("av01");
        image.Primary.Extents.Should().HaveCount(1);
        // The item's data is the AV1 payload: OBUs, a sequence header (obu_type 1) and a frame (6) among them. ravif
        // starts it with a temporal delimiter (2).
        var types = ObuTypes(image.Primary.Data(file));
        types.Should().Contain(1);
        types.Should().Contain(6);
        // ImageMagick reads the same size from the same file: the control that this one is a valid AVIF.
        using var magick = new MagickImage(file);
        ((int)magick.Width, (int)magick.Height).Should().Be((64, 48));
    }

    [NativeRequiredFact]
    public void The_alpha_plane_of_a_native_file_is_read_as_an_auxiliary_item()
    {
        var file = NativeAvif(32, 32, alpha: true);

        var image = AvifContainer.Read(file);

        var alpha = image.Referencing("auxl").ToList();
        alpha.Should().HaveCount(1);
        alpha[0].Type.Should().Be("av01");
        alpha[0].Length.Should().BeGreaterThan(0);
    }

    // ravif writes the colour in 4:4:4 and the alpha in a monochrome auxiliary item: the managed decoder must read both as
    // libheif does, the alpha to the sample and the colour within a step of the RGB conversion's rounding.
    [NativeRequiredFact]
    public void A_native_file_with_alpha_decodes_as_imagemagick_decodes_it()
    {
        var file = NativeAvif(64, 48, alpha: true);

        using var managed = AvifDecoder.Decode(file);
        using var magick = new MagickImage(file);
        magick.Depth = 8;
        var rgba = magick.ToByteArray(MagickFormat.Rgba);

        rgba.Length.Should().Be(managed.Pixels.Length);
        var alphaDiffering = 0;
        var colourWorst = 0;
        for (var i = 0; i < rgba.Length; i += 4)
        {
            if (rgba[i + 3] != managed.Pixels[i + 3])
                alphaDiffering++;
            for (var c = 0; c < 3; c++)
                colourWorst = Math.Max(colourWorst, Math.Abs(rgba[i + c] - managed.Pixels[i + c]));
        }

        alphaDiffering.Should().Be(0);
        colourWorst.Should().BeLessThanOrEqualTo(1);
    }

    [NativeRequiredFact]
    public void A_file_written_around_a_native_payload_opens_in_imagemagick_at_its_size()
    {
        var native = NativeAvif(80, 56, alpha: false);
        var read = AvifContainer.Read(native);

        var written = AvifContainerWriter.Write(read.Primary.Data(native), read.Width, read.Height, read.Configuration, read.Colour);

        using var magick = new MagickImage(written);
        ((int)magick.Width, (int)magick.Height).Should().Be((80, 56));
        magick.Format.Should().Be(MagickFormat.Avif);
        // And what it wrote reads back as what went in.
        var again = AvifContainer.Read(written);
        (again.Configuration with { ConfigObus = [] }).Should().Be(read.Configuration with { ConfigObus = [] });
        again.Configuration.ConfigObus.Should().Equal(read.Configuration.ConfigObus);
        again.Primary.Data(written).ToArray().Should().Equal(read.Primary.Data(native).ToArray());
    }

    [NativeRequiredFact]
    public void Identify_reads_the_size_from_the_header_alone()
    {
        var file = NativeAvif(64, 48, alpha: false);
        var payloadStart = AvifContainer.Read(file).Primary.Extents[0].Offset;

        // Every byte up to the payload, none of it.
        var info = ImageInfo.FromBytes(file.AsSpan(0, payloadStart));

        info.Should().Be(new ImageInfo(64, 48, ImageFormat.Avif));
    }

    [NativeRequiredFact]
    public void A_truncated_file_is_refused_as_a_decode_failure()
    {
        var file = NativeAvif(16, 16, alpha: false);
        var payloadStart = AvifContainer.Read(file).Primary.Extents[0].Offset;

        // Cut inside the meta box: the container cannot be read, and the caller hears it as a file that does not decode.
        var thrown = Record.Exception(() => ImageInfo.FromBytes(file.AsSpan(0, payloadStart / 2)));

        thrown.Should().BeOfType<ImagingException>();
        ((ImagingException)thrown!).Reason.Should().Be(ImagingError.DecodeFailed);
    }

    // Each OBU's type, walking the payload by the sizes its headers give (AV1 5.3): a payload that is not OBUs end to end
    // fails here.
    private static List<int> ObuTypes(ReadOnlySpan<byte> payload)
    {
        var types = new List<int>();
        var at = 0;
        while (at < payload.Length)
        {
            var header = payload[at];
            ((header & 0x02) != 0).Should().BeTrue("every OBU in an AVIF item carries its size");
            at += (header & 0x04) != 0 ? 2 : 1;
            long size = 0;
            for (var shift = 0; ; shift += 7)
            {
                var b = payload[at++];
                size |= (long)(b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                    break;
            }

            types.Add((header >> 3) & 0x0F);
            at += (int)size;
        }

        at.Should().Be(payload.Length);
        return types;
    }

    /// <summary>A gradient, with a transparent corner when <paramref name="alpha" />, encoded by the native library.</summary>
    internal static byte[] NativeAvif(int width, int height, bool alpha)
    {
        using var image = new PixelBuffer(width, height);
        var pixels = image.Pixels;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = ((y * width) + x) * 4;
                pixels[i] = (byte)(x * 255 / width);
                pixels[i + 1] = (byte)(y * 255 / height);
                pixels[i + 2] = 128;
                pixels[i + 3] = alpha && x < width / 2 && y < height / 2 ? (byte)0 : (byte)255;
            }
        }

        using var encoded = NativeCodec.Encode(image, ImageFormat.Avif, 80);
        return encoded.AsSpan().ToArray();
    }
}
