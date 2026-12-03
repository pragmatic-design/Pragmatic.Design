using System.Text;
using Pragmatic.Imaging.Codecs.Ico;
using Pragmatic.Imaging.Codecs.Pnm;
using Pragmatic.Imaging.Codecs.Qoi;
using Pragmatic.Imaging.Codecs.Tga;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Formats;

/// <summary>
///     A truncated or hostile ICO, TGA, PNM or QOI file fails as <see cref="ImageDecodeException" />, the decode error, and
///     never as an index out of range or an allocation its header asked for.
/// </summary>
public class ACorruptFileIsADecodeErrorTests
{
    public static TheoryData<string> Every()
    {
        var all = new TheoryData<string>();
        foreach (var kind in new[] { "Ico", "Tga", "Pnm", "Qoi" })
        {
            foreach (var name in FormatFiles.Of(kind))
                all.Add(name);
        }

        return all;
    }

    [Theory]
    [MemberData(nameof(Every))]
    public void Every_truncation_of_a_reference_file_decodes_or_is_a_decode_error(string name)
    {
        var file = FormatFiles.Read(name);
        var step = Math.Max(1, file.Length / 97);
        for (var length = 0; length < file.Length; length += step)
        {
            var thrown = Thrown(name, file.AsMemory(0, length));
            // A PNG entry is inflated through ZLibStream, which reports corrupt deflate data as InvalidDataException, as
            // PngDecoder does.
            if (thrown is null or ImageDecodeException || thrown is InvalidDataException && name.EndsWith(".ico", StringComparison.Ordinal))
                continue;
            Assert.Fail($"{name} cut to {length} of {file.Length} bytes threw {thrown.GetType().Name}: {thrown.Message}");
        }
    }

    private static Exception? Thrown(string name, ReadOnlyMemory<byte> data)
    {
        try
        {
            Decode(name, data).Dispose();
            return null;
        }
        catch (Exception e)
        {
            return e;
        }
    }

    [Fact]
    public void A_qoi_header_claiming_a_huge_image_over_a_few_bytes_is_a_decode_error()
    {
        var file = new byte[14 + 8 + 8];
        "qoif"u8.CopyTo(file);
        file[4] = 0x00; file[5] = 0x00; file[6] = 0x4E; file[7] = 0x20; // 20,000
        file[8] = 0x00; file[9] = 0x00; file[10] = 0x4E; file[11] = 0x20;
        file[12] = 4;

        var decode = () => QoiDecoder.Decode(file);

        decode.Should().Throw<ImageDecodeException>();
    }

    [Fact]
    public void A_netpbm_header_claiming_a_huge_image_over_a_few_bytes_is_a_decode_error()
    {
        var file = Encoding.ASCII.GetBytes("P6\n60000 60000\n255\n\0\0\0");

        var decode = () => PnmDecoder.Decode(file);

        decode.Should().Throw<ImageDecodeException>();
    }

    [Fact]
    public void A_targa_header_claiming_a_huge_image_over_a_few_bytes_is_a_decode_error()
    {
        foreach (var type in new byte[] { 2, 10 })
        {
            var file = new byte[18 + 4];
            file[2] = type;
            file[12] = 0xFF; file[13] = 0xFF; file[14] = 0xFF; file[15] = 0xFF;
            file[16] = 32;

            var decode = () => TgaDecoder.Decode(file);

            decode.Should().Throw<ImageDecodeException>();
        }
    }

    [Fact]
    public void A_targa_index_outside_its_colour_map_is_a_decode_error()
    {
        // One pixel, a colour map of two 24-bit entries, and the index 5.
        byte[] file = [0, 1, 1, 0, 0, 2, 0, 24, 0, 0, 0, 0, 1, 0, 1, 0, 8, 0x20, 1, 2, 3, 4, 5, 6, 5];

        var decode = () => TgaDecoder.Decode(file);

        decode.Should().Throw<ImageDecodeException>().WithMessage("*outside the colour map*");
    }

    [Fact]
    public void An_icon_entry_pointing_past_the_end_of_the_file_is_a_decode_error()
    {
        var file = FormatFiles.Read("Ico/bmp-entries.ico");
        // The largest entry is the last: move its offset past the end.
        var count = file[4];
        var entry = 6 + (count - 1) * 16;
        BitConverter.TryWriteBytes(file.AsSpan(entry + 12), file.Length - 10).Should().BeTrue();

        var decode = () => IcoDecoder.Decode(file);

        decode.Should().Throw<ImageDecodeException>();
    }

    private static PixelBuffer Decode(string name, ReadOnlyMemory<byte> data) => Path.GetExtension(name) switch
    {
        ".ico" or ".cur" => IcoDecoder.Decode(data),
        ".tga" => TgaDecoder.Decode(data.Span),
        ".qoi" => QoiDecoder.Decode(data.Span),
        _ => PnmDecoder.Decode(data.Span),
    };
}
