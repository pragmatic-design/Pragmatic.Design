using Pragmatic.Imaging.Codecs.Ico;
using Pragmatic.Imaging.Codecs.Pnm;
using Pragmatic.Imaging.Codecs.Qoi;
using Pragmatic.Imaging.Codecs.Tga;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Formats;

/// <summary>
///     Every ICO, CUR, TGA, PBM/PGM/PPM and QOI reference decodes to the pixels expected of it, exactly: Pillow's reading
///     as RGBA, or the 16-bit samples the script wrote. Each file's provenance is in its directory's manifest.
/// </summary>
public class EachFormatDecodesItsReferenceFilesTests
{
    public static TheoryData<string> Icons() => FormatFiles.Of("Ico");

    public static TheoryData<string> Targas() => FormatFiles.Of("Tga");

    public static TheoryData<string> Netpbm() => FormatFiles.Of("Pnm");

    public static TheoryData<string> QuiteOk() => FormatFiles.Of("Qoi");

    [Theory]
    [MemberData(nameof(Icons))]
    public void An_icon_or_cursor_decodes_to_its_largest_image(string name)
    {
        var file = FormatFiles.Read(name);
        IcoDecoder.IsIco(file).Should().BeTrue();

        using var image = IcoDecoder.Decode(file);

        IcoDecoder.Identify(file).Should().Be((image.Width, image.Height));
        AssertRgba(name, image);
    }

    [Theory]
    [MemberData(nameof(Targas))]
    public void A_targa_decodes_as_its_reference(string name)
    {
        var file = FormatFiles.Read(name);
        TgaDecoder.IsTga(file).Should().BeTrue();

        using var image = TgaDecoder.Decode(file);

        TgaDecoder.Identify(file).Should().Be((image.Width, image.Height));
        AssertRgba(name, image);
    }

    [Theory]
    [MemberData(nameof(Netpbm))]
    public void A_netpbm_file_decodes_as_its_reference(string name)
    {
        var file = FormatFiles.Read(name);
        PnmDecoder.IsPnm(file).Should().BeTrue();

        using var image = PnmDecoder.Decode(file);

        PnmDecoder.Identify(file).Should().Be((image.Width, image.Height));
        if (FormatFiles.Samples(name) is { } samples)
        {
            image.Format.Should().Be(name.EndsWith(".ppm", StringComparison.Ordinal) ? PixelFormat.Rgb16 : PixelFormat.Gray16);
            image.Pixels.ToArray().Should().Equal(samples);
            return;
        }

        AssertRgba(name, image);
    }

    [Theory]
    [MemberData(nameof(QuiteOk))]
    public void A_qoi_file_decodes_as_its_reference(string name)
    {
        var file = FormatFiles.Read(name);
        QoiDecoder.IsQoi(file).Should().BeTrue();

        using var image = QoiDecoder.Decode(file);

        QoiDecoder.Identify(file).Should().Be((image.Width, image.Height));
        AssertRgba(name, image);
    }

    [Theory]
    // No extension area: the fourth byte is alpha.
    [InlineData(null, new byte[] { 40, 80, 120, 0, 40, 80, 120, 128 })]
    // Attributes type 0, no alpha; 1 and 2, undefined data: opaque, the colours as stored.
    [InlineData((byte)0, new byte[] { 40, 80, 120, 255, 40, 80, 120, 255 })]
    [InlineData((byte)1, new byte[] { 40, 80, 120, 255, 40, 80, 120, 255 })]
    [InlineData((byte)2, new byte[] { 40, 80, 120, 255, 40, 80, 120, 255 })]
    // 3, alpha.
    [InlineData((byte)3, new byte[] { 40, 80, 120, 0, 40, 80, 120, 128 })]
    // 4, premultiplied: each colour divided by its alpha, round(c × 255 / a); alpha 0 leaves the colour as stored.
    [InlineData((byte)4, new byte[] { 40, 80, 120, 0, 80, 159, 239, 128 })]
    public void A_targa_extension_area_says_what_the_fourth_byte_is(byte? attributes, byte[] expected)
    {
        // Two 32-bit pixels, BGRA, of colour (40, 80, 120) and alpha 0 and 128, top-down; then, when asked, a 495-byte
        // extension area whose attributes type is its last byte; then the version 2 footer.
        var file = new List<byte> { 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 1, 0, 32, 0x28 };
        file.AddRange([120, 80, 40, 0, 120, 80, 40, 128]);
        var extension = 0;
        if (attributes is { } type)
        {
            extension = file.Count;
            var area = new byte[495];
            area[0] = 0xEF;
            area[1] = 0x01;
            area[494] = type;
            file.AddRange(area);
        }

        file.AddRange(BitConverter.GetBytes(extension));
        file.AddRange(new byte[4]);
        file.AddRange("TRUEVISION-XFILE.\0"u8.ToArray());

        using var image = TgaDecoder.Decode(file.ToArray());

        image.Pixels.ToArray().Should().Equal(expected);
    }

    private static void AssertRgba(string name, PixelBuffer image)
    {
        image.Format.Should().Be(PixelFormat.Rgba8);
        var expected = FormatFiles.Rgba(name);
        var actual = image.Pixels.ToArray();
        actual.Length.Should().Be(expected.Length, "the image is the size Pillow read");
        for (var i = 0; i < actual.Length; i++)
        {
            if (actual[i] != expected[i])
                Assert.Fail($"{name}: pixel {i / 4 % image.Width},{i / 4 / image.Width} channel {i % 4} is {actual[i]}, Pillow read {expected[i]}.");
        }
    }
}
