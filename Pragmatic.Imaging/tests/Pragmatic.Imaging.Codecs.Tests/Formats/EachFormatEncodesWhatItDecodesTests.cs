using System.Buffers.Binary;
using System.Text;
using Pragmatic.Imaging.Codecs.Ico;
using Pragmatic.Imaging.Codecs.Pnm;
using Pragmatic.Imaging.Codecs.Qoi;
using Pragmatic.Imaging.Codecs.Tga;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Formats;

/// <summary>
///     What the ICO, TGA, PNM and QOI encoders write: a QOI byte for byte as the reference encoder (Pillow's) writes it,
///     and for the others the layout this module promises, read back unchanged by decoders held to Pillow's readings.
/// </summary>
public class EachFormatEncodesWhatItDecodesTests
{
    public static TheoryData<string> QuiteOk() => FormatFiles.Of("Qoi");

    [Theory]
    [MemberData(nameof(QuiteOk))]
    public void A_qoi_file_is_written_byte_for_byte_as_the_reference_encoder_writes_it(string name)
    {
        var file = FormatFiles.Read(name);
        using var image = QoiDecoder.Decode(file);

        var written = QoiEncoder.Encode(image);

        var at = written.AsSpan().CommonPrefixLength(file);
        if (at < Math.Max(written.Length, file.Length))
            Assert.Fail($"{name}: byte {at} of {written.Length} differs from the reference's {file.Length}: "
                        + $"{Convert.ToHexString(written.AsSpan(Math.Max(0, at - 4), Math.Min(12, written.Length - Math.Max(0, at - 4))))} written, "
                        + $"{Convert.ToHexString(file.AsSpan(Math.Max(0, at - 4), Math.Min(12, file.Length - Math.Max(0, at - 4))))} expected.");
    }

    [Fact]
    public void A_targa_with_alpha_is_run_length_true_colour_of_32_bits_bottom_up_and_reads_back_unchanged()
    {
        using var image = TgaDecoder.Decode(FormatFiles.Read("Tga/rgba.tga"));

        var file = TgaEncoder.Encode(image);

        file[2].Should().Be(10, "image type 10 is run-length true colour");
        file[16].Should().Be(32);
        (file[17] & 0x0F).Should().Be(8, "the descriptor names eight alpha bits");
        (file[17] & 0x30).Should().Be(0, "rows are stored bottom to top, left to right");
        Encoding.ASCII.GetString(file, file.Length - 18, 18).Should().Be("TRUEVISION-XFILE.\0");
        using var back = TgaDecoder.Decode(file);
        back.Pixels.ToArray().Should().Equal(image.Pixels.ToArray());
    }

    [Fact]
    public void An_opaque_targa_is_written_in_24_bits_with_no_alpha_bit()
    {
        using var image = TgaDecoder.Decode(FormatFiles.Read("Tga/rgb.tga"));

        var file = TgaEncoder.Encode(image);

        file[16].Should().Be(24);
        (file[17] & 0x0F).Should().Be(0);
        using var back = TgaDecoder.Decode(file);
        back.Pixels.ToArray().Should().Equal(image.Pixels.ToArray());
    }

    [Fact]
    public void A_targa_packet_never_crosses_a_row()
    {
        // Two rows of one colour: a writer that ran packets across rows would write one packet of six.
        // Alpha 200 too: the image is not opaque, so each pixel takes four bytes.
        using var image = new PixelBuffer(3, 2);
        image.Pixels.Fill(200);

        var file = TgaEncoder.Encode(image);

        file.AsSpan(18, 1 + 4).ToArray().Should().Equal(0x82, 200, 200, 200, 200);
        file.AsSpan(18 + 5, 1 + 4).ToArray().Should().Equal(0x82, 200, 200, 200, 200);
    }

    [Fact]
    public void A_targa_wider_than_the_format_describes_is_refused()
    {
        using var image = new PixelBuffer(65_536, 1);

        var write = () => TgaEncoder.Encode(image);

        write.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void An_icon_below_256_pixels_is_a_32_bit_bitmap_whose_mask_marks_what_alpha_hides()
    {
        using var image = IcoDecoder.Decode(FormatFiles.Read("Ico/bmp-entries.ico"));

        var file = IcoEncoder.Encode(image);

        BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(4)).Should().Be(1, "one entry");
        BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(22)).Should().Be(40, "the entry starts with a BITMAPINFOHEADER");
        BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(22 + 8)).Should().Be(96, "the height counts the mask");
        BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(22 + 14)).Should().Be(32);
        // The mask follows the pixels, one bit a pixel, each row of 48 padded to eight bytes, bottom row first.
        var mask = file.AsSpan(22 + 40 + 48 * 48 * 4);
        mask.Length.Should().Be(8 * 48);
        var pixels = image.Pixels;
        for (var y = 0; y < 48; y++)
        {
            for (var x = 0; x < 48; x++)
            {
                var masked = (mask[(47 - y) * 8 + x / 8] & (0x80 >> (x % 8))) != 0;
                masked.Should().Be(pixels[(y * 48 + x) * 4 + 3] == 0, $"pixel {x},{y}");
            }
        }

        using var back = IcoDecoder.Decode(file);
        back.Pixels.ToArray().Should().Equal(image.Pixels.ToArray());
    }

    [Fact]
    public void An_icon_of_256_pixels_is_a_png_entry_whose_size_is_written_as_zero()
    {
        using var image = IcoDecoder.Decode(FormatFiles.Read("Ico/large.ico"));
        image.Width.Should().Be(256);

        var file = IcoEncoder.Encode(image);

        file[6].Should().Be(0);
        file[7].Should().Be(0);
        file.AsSpan(22, 4).ToArray().Should().Equal(0x89, (byte)'P', (byte)'N', (byte)'G');
        using var back = IcoDecoder.Decode(file);
        back.Pixels.ToArray().Should().Equal(image.Pixels.ToArray());
    }

    [Fact]
    public void An_icon_larger_than_256_pixels_is_refused()
    {
        using var image = new PixelBuffer(257, 16);

        var write = () => IcoEncoder.Encode(image);

        write.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void A_grey_image_is_written_as_binary_pgm_and_a_colour_one_as_binary_ppm()
    {
        using var grey = PnmDecoder.Decode(FormatFiles.Read("Pnm/grey.pgm"));
        using var colour = PnmDecoder.Decode(FormatFiles.Read("Pnm/rgb.ppm"));

        var pgm = PnmEncoder.Encode(grey);
        var ppm = PnmEncoder.Encode(colour);

        Encoding.ASCII.GetString(pgm, 0, 2).Should().Be("P5");
        Encoding.ASCII.GetString(ppm, 0, 2).Should().Be("P6");
        using var greyBack = PnmDecoder.Decode(pgm);
        using var colourBack = PnmDecoder.Decode(ppm);
        greyBack.Pixels.ToArray().Should().Equal(grey.Pixels.ToArray());
        colourBack.Pixels.ToArray().Should().Equal(colour.Pixels.ToArray());
    }

    [Theory]
    [InlineData("Pnm/grey16.pgm", "P5")]
    [InlineData("Pnm/rgb16.ppm", "P6")]
    public void Sixteen_bit_samples_are_written_at_sixteen_bits(string name, string kind)
    {
        using var image = PnmDecoder.Decode(FormatFiles.Read(name));

        var file = PnmEncoder.Encode(image);

        Encoding.ASCII.GetString(file, 0, 2).Should().Be(kind);
        using var back = PnmDecoder.Decode(file);
        back.Format.Should().Be(image.Format);
        back.Pixels.ToArray().Should().Equal(image.Pixels.ToArray());
    }

    [Fact]
    public void A_netpbm_file_drops_alpha_and_keeps_the_colours()
    {
        using var image = QoiDecoder.Decode(FormatFiles.Read("Qoi/coffee-rgba.qoi"));

        using var back = PnmDecoder.Decode(PnmEncoder.Encode(image));

        var expected = image.Pixels.ToArray();
        for (var i = 3; i < expected.Length; i += 4)
            expected[i] = 255;
        back.Pixels.ToArray().Should().Equal(expected);
    }
}
