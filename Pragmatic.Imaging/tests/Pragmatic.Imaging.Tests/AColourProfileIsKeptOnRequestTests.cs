using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Color;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.WebP;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     With <see cref="ColorProfileHandling.Keep" /> a JPEG or PNG keeps its pixels and its profile: the profile is
///     written back when the image is saved as JPEG or PNG, byte for byte, and a format that cannot carry it gets the
///     pixels converted to sRGB instead, so the colours stay right either way.
/// </summary>
public class AColourProfileIsKeptOnRequestTests
{
    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "Icc");

    private static readonly ImagingOptions Keep = new() { ColorProfile = ColorProfileHandling.Keep };

    private static byte[] Read(string name) => File.ReadAllBytes(Path.Combine(Files, name));

    [Fact]
    public void A_png_saved_as_png_keeps_its_pixels_and_its_profile()
    {
        var source = Read("chart-AdobeCompat-v4.png");
        using var pipeline = ImagePipeline.Load(source, Keep);

        var saved = pipeline.Encode(ImageFormat.Png);

        EmbeddedProfiles.FromPng(saved)!.Data.Should().Equal(EmbeddedProfiles.FromPng(source)!.Data);
        using var stored = PngDecoder.Decode(source);
        using var written = PngDecoder.Decode(saved);
        written.Pixels.SequenceEqual(stored.Pixels).Should().BeTrue("the pixels are the file's, not converted");
    }

    [Fact]
    public void A_jpeg_saved_as_jpeg_keeps_its_profile()
    {
        var source = Read("chart-DisplayP3-v4.jpg");
        using var pipeline = ImagePipeline.Load(source, Keep);

        var saved = pipeline.Encode(ImageFormat.Jpeg, quality: 95);

        EmbeddedProfiles.FromJpeg(saved)!.Data.Should().Equal(EmbeddedProfiles.FromJpeg(source)!.Data);
    }

    [Fact]
    public void A_png_saved_as_jpeg_through_a_stream_carries_the_profile_across()
    {
        var source = Read("chart-ProPhoto-v4.png");
        using var pipeline = ImagePipeline.Load(source, Keep);
        using var output = new MemoryStream();

        pipeline.EncodeTo(output, ImageFormat.Jpeg, quality: 95);

        EmbeddedProfiles.FromJpeg(output.ToArray())!.Data.Should().Equal(EmbeddedProfiles.FromPng(source)!.Data);
    }

    [Fact]
    public void A_format_that_cannot_carry_the_profile_gets_the_srgb_colours()
    {
        var source = Read("chart-Rec2020-v4.png");
        using var kept = ImagePipeline.Load(source, Keep);
        using var converted = ImagePipeline.Load(source);

        using var fromKept = WebPDecoder.Decode(kept.EncodeWebP(WebPEncoding.Lossless));
        using var fromConverted = WebPDecoder.Decode(converted.EncodeWebP(WebPEncoding.Lossless));

        fromKept.Pixels.SequenceEqual(fromConverted.Pixels).Should().BeTrue("a WebP written from kept pixels shows what an sRGB load shows");
    }

    [Fact]
    public void Converting_a_copy_for_one_format_leaves_the_kept_pixels_alone()
    {
        var source = Read("chart-Rec2020-v4.png");
        using var pipeline = ImagePipeline.Load(source, Keep);

        _ = pipeline.Encode(ImageFormat.Bmp);
        var saved = pipeline.Encode(ImageFormat.Png);

        using var stored = PngDecoder.Decode(source);
        using var written = PngDecoder.Decode(saved);
        written.Pixels.SequenceEqual(stored.Pixels).Should().BeTrue();
    }

    [Fact]
    public void By_default_the_profile_is_converted_and_not_written()
    {
        using var pipeline = ImagePipeline.Load(Read("chart-AdobeCompat-v4.png"));

        EmbeddedProfiles.FromPng(pipeline.Encode(ImageFormat.Png)).Should().BeNull();
        EmbeddedProfiles.FromJpeg(pipeline.Encode(ImageFormat.Jpeg)).Should().BeNull();
    }

    [Fact]
    public void A_profile_larger_than_one_segment_is_split_across_app2_segments_in_order()
    {
        var profile = Padded(Read("DisplayP3-v4.icc"), 200_000);
        using var image = new PixelBuffer(16, 16);
        using var output = new MemoryStream();

        JpegEncoder.Write(image, output, profile: profile);

        EmbeddedProfiles.FromJpeg(output.ToArray())!.Data.Should().Equal(profile.Data);
    }

    [Fact]
    public void A_png_encoder_refuses_an_rgb_profile_on_grey_pixels()
    {
        using var image = new PixelBuffer(4, 4, PixelFormat.Gray16);
        using var output = new MemoryStream();

        var write = () => PngEncoder.Write(image, output, profile: IccProfile.Parse(Read("AdobeCompat-v4.icc")));

        write.Should().Throw<ArgumentException>();
    }

    /// <summary>The profile with zeros after its last tag and its declared size raised to match: still a valid profile.</summary>
    private static IccProfile Padded(byte[] profile, int size)
    {
        var padded = new byte[size];
        profile.CopyTo(padded, 0);
        BinaryPrimitives.WriteUInt32BigEndian(padded, (uint)size);
        return IccProfile.Parse(padded);
    }
}
