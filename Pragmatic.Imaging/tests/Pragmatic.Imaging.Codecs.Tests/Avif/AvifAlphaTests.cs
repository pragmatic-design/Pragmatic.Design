using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Avif;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Avif;

/// <summary>
///     The alpha item, written and read: the encoder writes one for an image less than opaque and none for an opaque one,
///     the decoder reads it back, and refuses the two kinds of alpha it does not convert rather than showing them wrong.
/// </summary>
public class AvifAlphaTests
{
    private const int Width = 64;
    private const int Height = 48;

    [Fact]
    public void A_translucent_image_is_written_with_an_alpha_item_the_decoder_reads()
    {
        using var image = Translucent();

        var file = AvifEncoder.Encode(image, 90);

        var container = AvifContainer.Read(file);
        container.Alpha.Should().NotBeNull();
        container.AlphaPremultiplied.Should().BeFalse();
        using var decoded = AvifDecoder.Decode(file);
        for (var y = 0; y < Height; y++)
        {
            var row = decoded.Row(y);
            for (var x = 0; x < Width; x++)
                Math.Abs(row[(x * 4) + 3] - Alpha(x)).Should().BeLessThan(8, $"the alpha at ({x}, {y})");
        }
    }

    [Fact]
    public void An_opaque_image_is_written_without_an_alpha_item_and_decodes_opaque()
    {
        using var image = Translucent();
        for (var i = 3; i < image.Pixels.Length; i += 4)
            image.Pixels[i] = 255;

        var file = AvifEncoder.Encode(image, 90);

        AvifContainer.Read(file).Alpha.Should().BeNull();
        using var decoded = AvifDecoder.Decode(file);
        for (var i = 3; i < decoded.Pixels.Length; i += 4)
            decoded.Pixels[i].Should().Be(255);
    }

    // AVIF requires a full-range alpha (AV1 Image File Format 1.2, 4.1); libavif stretches a limited-range one, which no
    // reference here can confirm, so the decoder refuses it.
    [Fact]
    public void A_limited_range_alpha_plane_is_refused()
    {
        using var image = Translucent();
        var file = AvifEncoder.Encode(image, 90);
        var alpha = AvifContainer.Read(file).Alpha!;
        // The sequence header OBU's payload starts after its header byte and one byte of size; color_range follows the
        // fixed fields of a reduced still-picture header, the two size fields and the six flags, high_bitdepth,
        // mono_chrome and color_description_present_flag.
        var widthBits = 32 - System.Numerics.BitOperations.LeadingZeroCount((uint)(Width - 1));
        var heightBits = 32 - System.Numerics.BitOperations.LeadingZeroCount((uint)(Height - 1));
        var bit = 3 + 1 + 1 + 5 + 4 + 4 + widthBits + heightBits + 6 + 1 + 1 + 1;
        var at = alpha.Extents[0].Offset + 2 + (bit / 8);
        var mask = (byte)(0x80 >> (bit % 8));
        (file[at] & mask).Should().NotBe(0, "the encoder writes a full-range alpha");
        file[at] &= (byte)~mask;

        var decode = () => AvifDecoder.Decode(file);

        decode.Should().Throw<ImageDecodeException>().WithMessage("*alpha plane in limited range*");
    }

    [Fact]
    public void A_colour_premultiplied_by_its_alpha_is_refused()
    {
        using var image = Translucent();
        var file = WithPrem(AvifEncoder.Encode(image, 90));
        AvifContainer.Read(file).AlphaPremultiplied.Should().BeTrue();

        var decode = () => AvifDecoder.Decode(file);

        decode.Should().Throw<ImageDecodeException>().WithMessage("*premultiplied*");
    }

    private static int Alpha(int x) => x * 255 / (Width - 1);

    private static PixelBuffer Translucent()
    {
        var image = new PixelBuffer(Width, Height);
        for (var y = 0; y < Height; y++)
        {
            var row = image.Row(y);
            for (var x = 0; x < Width; x++)
            {
                row[x * 4] = (byte)(50 + (x * 3));
                row[(x * 4) + 1] = (byte)(40 + (y * 4));
                row[(x * 4) + 2] = 128;
                row[(x * 4) + 3] = (byte)Alpha(x);
            }
        }

        return image;
    }

    // The file with a second iref entry, 'prem' from the colour item (1) to the alpha item (2), after the 'auxl' one: the
    // iref and meta boxes grow by the entry, and every iloc offset into mdat moves past it.
    private static byte[] WithPrem(byte[] file)
    {
        ReadOnlySpan<byte> entry = [0, 0, 0, 14, (byte)'p', (byte)'r', (byte)'e', (byte)'m', 0, 1, 0, 1, 0, 2];
        var iref = file.AsSpan().IndexOf("iref"u8) - 4;
        var irefSize = (int)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(iref));
        var end = iref + irefSize;
        var result = new byte[file.Length + entry.Length];
        file.AsSpan(0, end).CopyTo(result);
        entry.CopyTo(result.AsSpan(end));
        file.AsSpan(end).CopyTo(result.AsSpan(end + entry.Length));

        Grow(result, iref, entry.Length);
        Grow(result, result.AsSpan().IndexOf("meta"u8) - 4, entry.Length);
        var iloc = result.AsSpan().IndexOf("iloc"u8) + 4;
        // version and flags, the sizes (four-byte offsets and lengths, no base offset), the count, then per item: ID, data
        // reference, extent count, offset, length.
        var count = BinaryPrimitives.ReadUInt16BigEndian(result.AsSpan(iloc + 6));
        for (var item = 0; item < count; item++)
            Grow(result, iloc + 8 + (item * 14) + 6, entry.Length);
        return result;
    }

    private static void Grow(byte[] file, int at, int by) =>
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(at), BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(at)) + (uint)by);
}
