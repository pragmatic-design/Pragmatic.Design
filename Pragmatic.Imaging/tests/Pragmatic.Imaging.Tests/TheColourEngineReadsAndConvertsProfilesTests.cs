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
