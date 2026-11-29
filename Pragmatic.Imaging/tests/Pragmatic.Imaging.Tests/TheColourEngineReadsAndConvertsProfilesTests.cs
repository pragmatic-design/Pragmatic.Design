using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Color;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The colour engine's parts the chart test does not reach on its own: the 16-bit and float paths, the skip for a
///     profile that is sRGB, and the profiles it must ignore (cut, corrupt, not a profile) without failing the decode.
/// </summary>
public class TheColourEngineReadsAndConvertsProfilesTests
{
    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Icc");

    private static IccProfile Profile(string name) => IccProfile.Parse(File.ReadAllBytes(Path.Combine(Files, name)));

    [Theory]
    [InlineData(PixelFormat.Rgba16)]
    [InlineData(PixelFormat.RgbaFloat)]
    public void A_deep_buffer_converts_to_what_the_8_bit_path_gives(PixelFormat format)
    {
        var profile = Profile("AdobeCompat-v4.icc");
        using var narrow = Chart();
        using var deep = Widen(narrow, format);

        SrgbConversion.Convert(narrow, profile).Should().BeTrue();
        SrgbConversion.Convert(deep, profile).Should().BeTrue();

        using var narrowed = PixelConversion.ToRgba8(deep);
        var a = narrowed.Pixels;
        var e = narrow.Pixels;
        for (var i = 0; i < e.Length; i++)
            Math.Abs(a[i] - e[i]).Should().BeLessThanOrEqualTo(1, $"{format}: byte {i} is {a[i]}, the 8-bit path gives {e[i]}");
    }

    [Fact]
    public void A_profile_that_is_srgb_leaves_an_8_bit_image_untouched()
    {
        using var image = Chart();
        var before = image.Pixels.ToArray();

        SrgbConversion.Convert(image, Profile("sRGB-v2-micro.icc")).Should().BeFalse();

        image.Pixels.SequenceEqual(before).Should().BeTrue();
    }

    [Fact]
    public void A_profile_that_is_not_srgb_changes_the_pixels()
    {
        using var image = Chart();
        var before = image.Pixels.ToArray();

        SrgbConversion.Convert(image, Profile("ProPhoto-v4.icc")).Should().BeTrue();

        image.Pixels.SequenceEqual(before).Should().BeFalse();
    }

    [Fact]
    public void A_png_whose_profile_is_corrupt_reads_as_it_would_without_one()
    {
        var png = File.ReadAllBytes(Path.Combine(Files, "chart-ProPhoto-v4.png"));
        var corrupt = CorruptIccp(png);

        EmbeddedProfiles.FromPng(corrupt).Should().BeNull();
        using var pipeline = ImagePipeline.Load(corrupt);
        using var decoded = PngDecoder.Decode(pipeline.Encode(ImageFormat.Png));
        using var raw = PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Files, "chart.png")));
        decoded.Pixels.SequenceEqual(raw.Pixels).Should().BeTrue();
    }

    [Fact]
    public void A_jpeg_with_one_of_two_profile_segments_is_read_without_the_profile()
    {
        var jpeg = File.ReadAllBytes(Path.Combine(Files, "chart-AdobeCompat-v4.jpg"));
        var cut = DeclareTwoSegments(jpeg);

        EmbeddedProfiles.FromJpeg(jpeg).Should().NotBeNull();
        EmbeddedProfiles.FromJpeg(cut).Should().BeNull();
    }

    [Fact]
    public void Bytes_that_are_not_a_profile_are_refused()
    {
        var profile = File.ReadAllBytes(Path.Combine(Files, "AdobeCompat-v4.icc"));

        var unsigned = (byte[])profile.Clone();
        unsigned[36] = (byte)'x';
        Assert.Throws<ImageDecodeException>(() => IccProfile.Parse(unsigned));

        var outOfBounds = (byte[])profile.Clone();
        BinaryPrimitives.WriteUInt32BigEndian(outOfBounds.AsSpan(128 + 4 + 8), (uint)profile.Length); // first tag's size
        Assert.Throws<ImageDecodeException>(() => IccProfile.Parse(outOfBounds));

        Assert.Throws<ImageDecodeException>(() => IccProfile.Parse(profile.AsSpan(0, 100)));
    }

    [Fact]
    public void A_matrix_trc_profile_is_read_with_its_model()
    {
        var profile = Profile("DisplayP3-v4.icc");

        profile.MajorVersion.Should().Be(4);
        profile.ColorSpace.Should().Be("RGB ");
        profile.ConnectionSpace.Should().Be("XYZ ");
        profile.MatrixShaper.Should().NotBeNull();
    }

    [Fact]
    public void A_grey_profile_is_read_with_its_tone_curve()
    {
        var profile = Profile("Grey-g18.icc");

        profile.ColorSpace.Should().Be("GRAY");
        profile.GrayTrc.Should().NotBeNull();
        profile.MatrixShaper.Should().BeNull();
    }

    [Theory]
    [InlineData(PixelFormat.Rgba16)]
    [InlineData(PixelFormat.RgbaFloat)]
    [InlineData(PixelFormat.Gray16)]
    public void A_deep_buffer_with_a_grey_profile_converts_to_what_the_8_bit_path_gives(PixelFormat format)
    {
        var profile = Profile("Grey-g18.icc");
        using var narrow = new PixelBuffer(256, 1);
        for (var v = 0; v < 256; v++)
            narrow.Pixels.Slice(v * 4, 4).Fill((byte)v);
        using var deep = format == PixelFormat.Gray16 ? Grey16(narrow) : Widen(narrow, format);

        SrgbConversion.Convert(narrow, profile).Should().BeTrue();
        SrgbConversion.Convert(deep, profile).Should().BeTrue();

        for (var v = 0; v < 256; v++)
        {
            var expected = narrow.Pixels[v * 4];
            var actual = Level(deep, v);
            Math.Abs(actual - expected).Should().BeLessThanOrEqualTo(1, $"{format}: level {v} gives {actual}, the 8-bit path {expected}");
        }
    }

    [Fact]
    public void A_grey_profile_leaves_alpha_alone()
    {
        using var image = new PixelBuffer(1, 1);
        image.Pixels.Fill(100);

        SrgbConversion.Convert(image, Profile("Grey-g18.icc")).Should().BeTrue();

        image.Pixels[3].Should().Be(100);
        image.Pixels[0].Should().NotBe(100);
    }

    [Fact]
    public void A_grey_profile_is_converted_even_when_profiles_are_kept()
    {
        var options = new ImagingOptions { ColorProfile = ColorProfileHandling.Keep };
        using var kept = ImagePipeline.Load(File.ReadAllBytes(Path.Combine(Files, "grey-Grey-g18.png")), options);
        using var converted = ImagePipeline.Load(File.ReadAllBytes(Path.Combine(Files, "grey-Grey-g18.png")));

        var png = kept.Encode(ImageFormat.Png);

        EmbeddedProfiles.FromPng(png).Should().BeNull("a grey profile cannot ride on the RGB PNG the pipeline writes");
        png.Should().Equal(converted.Encode(ImageFormat.Png));
    }

    [Fact]
    public void A_lut_profile_is_read_with_its_table()
    {
        foreach (var name in new[] { "Lut-mft2-XYZ-v2.icc", "Lut-mft1-Lab-v2.icc", "Lut-mAB-Lab-v4.icc" })
        {
            var profile = Profile(name);
            profile.HasLookupTable.Should().BeTrue(name);
            profile.MatrixShaper.Should().BeNull(name);
        }

        Profile("AdobeCompat-v4.icc").HasLookupTable.Should().BeFalse();
    }

    // Greys only: they are inside sRGB, where the float path's exact stages and the 8 and 16-bit paths' 33-point grid
    // agree; on colours out of sRGB's gamut the grid, LittleCMS's as much as this engine's, can be several levels off.
    [Theory]
    [InlineData(PixelFormat.Rgba16)]
    [InlineData(PixelFormat.RgbaFloat)]
    public void A_deep_buffer_with_a_lut_profile_converts_to_what_the_8_bit_path_gives(PixelFormat format)
    {
        var profile = Profile("Lut-mAB-Lab-v4.icc");
        using var narrow = new PixelBuffer(256, 1);
        for (var v = 0; v < 256; v++)
        {
            narrow.Pixels.Slice(v * 4, 3).Fill((byte)v);
            narrow.Pixels[v * 4 + 3] = 255;
        }

        using var deep = Widen(narrow, format);

        SrgbConversion.Convert(narrow, profile).Should().BeTrue();
        SrgbConversion.Convert(deep, profile).Should().BeTrue();

        for (var v = 0; v < 256; v++)
        {
            for (var c = 0; c < 3; c++)
            {
                var expected = narrow.Pixels[v * 4 + c];
                var actual = format == PixelFormat.RgbaFloat
                    ? (int)Math.Round(MemoryMarshal.Cast<byte, float>(deep.Pixels)[v * 4 + c] * 255)
                    : (int)Math.Round(MemoryMarshal.Cast<byte, ushort>(deep.Pixels)[v * 4 + c] / 257.0);
                Math.Abs(actual - expected).Should().BeLessThanOrEqualTo(1, $"{format}: grey {v}, channel {c} gives {actual}, the 8-bit path {expected}");
            }
        }
    }

    private static PixelBuffer Grey16(PixelBuffer rgba)
    {
        var grey = new PixelBuffer(rgba.Width, rgba.Height, PixelFormat.Gray16);
        var samples = MemoryMarshal.Cast<byte, ushort>(grey.Pixels);
        for (var i = 0; i < samples.Length; i++)
            samples[i] = (ushort)(rgba.Pixels[i * 4] * 257);
        return grey;
    }

    // The level of pixel v of a deep buffer, on the 8-bit scale.
    private static int Level(PixelBuffer deep, int v) => deep.Format switch
    {
        PixelFormat.RgbaFloat => (int)Math.Round(MemoryMarshal.Cast<byte, float>(deep.Pixels)[v * 4] * 255),
        PixelFormat.Gray16 => (int)Math.Round(MemoryMarshal.Cast<byte, ushort>(deep.Pixels)[v] / 257.0),
        _ => (int)Math.Round(MemoryMarshal.Cast<byte, ushort>(deep.Pixels)[v * 4] / 257.0),
    };

    private static PixelBuffer Chart() => PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Files, "chart.png")));

    private static PixelBuffer Widen(PixelBuffer rgba, PixelFormat format)
    {
        var deep = format == PixelFormat.Rgba16 ? PixelConversion.ToRgba16(rgba) : new PixelBuffer(rgba.Width, rgba.Height, format);
        if (format == PixelFormat.RgbaFloat)
        {
            var floats = MemoryMarshal.Cast<byte, float>(deep.Pixels);
            for (var i = 0; i < floats.Length; i++)
                floats[i] = rgba.Pixels[i] / 255f;
        }

        return deep;
    }

    // The iCCP chunk's zlib stream with its first deflate byte flipped, and the chunk's CRC recomputed: a well-formed
    // chunk, as the decoder checks it, that holds no profile.
    private static byte[] CorruptIccp(byte[] png)
    {
        var copy = (byte[])png.Clone();
        var at = 8;
        while (at < copy.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(copy.AsSpan(at));
            if (copy.AsSpan(at + 4, 4).SequenceEqual("iCCP"u8))
            {
                var data = at + 8;
                var name = Array.IndexOf(copy, (byte)0, data) - data;
                copy[data + name + 2 + 2] ^= 0xFF; // past the name, its terminator, the method byte and zlib's two-byte header
                BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan(data + length), Crc32(copy.AsSpan(at + 4, 4 + length)));
                return copy;
            }

            at += 12 + length;
        }

        throw new InvalidOperationException("The PNG has no iCCP chunk.");
    }

    // CRC-32 as PNG defines it: reflected, polynomial 0xEDB88320, over the chunk type and data.
    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }

        return ~crc;
    }

    // The APP2 segment's count byte raised to 2: one part of two, the second never comes.
    private static byte[] DeclareTwoSegments(byte[] jpeg)
    {
        var copy = (byte[])jpeg.Clone();
        var signature = "ICC_PROFILE\0"u8.ToArray();
        for (var i = 0; i + signature.Length + 2 < copy.Length; i++)
        {
            if (copy.AsSpan(i, signature.Length).SequenceEqual(signature))
            {
                copy[i + signature.Length + 1] = 2;
                return copy;
            }
        }

        throw new InvalidOperationException("The JPEG has no ICC_PROFILE segment.");
    }
}
