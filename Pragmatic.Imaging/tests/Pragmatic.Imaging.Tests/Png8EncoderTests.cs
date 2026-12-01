using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Color;
using Pragmatic.Imaging.Codecs.Gif;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Testing.Assertions;
using SkiaSharp;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The indexed PNG read back by SkiaSharp, a decoder independent of the encoder. An image of at most 256 colours, alpha
///     counted, comes back exactly, at the bit depth its palette needs. A photograph comes back as the GIF encoder's file does,
///     pixel for pixel, since both take the same palette and mapping; that palette's quality against the native library's
///     NeuQuant is held by <c>TheGifEncoderHoldsItsQualityTests</c>. Tolerance: none.
/// </summary>
public class Png8EncoderTests
{
    private static readonly string Photographs = Path.Combine(AppContext.BaseDirectory, "References", "Photographs");
    private static readonly string Icc = Path.Combine(AppContext.BaseDirectory, "References", "Icc");

    [Theory]
    [InlineData(2, 1)]
    [InlineData(4, 2)]
    [InlineData(16, 4)]
    [InlineData(200, 8)]
    public void An_image_of_few_colours_comes_back_exactly_at_the_depth_it_needs(int colours, int depth)
    {
        // 37 x 23: no row a whole number of bytes at depths under 8. Some colours translucent, one fully transparent.
        var random = new Random(986);
        var palette = new byte[colours][];
        for (var k = 0; k < colours; k++)
            palette[k] = [(byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), (byte)(k == 0 ? 0 : k % 3 == 0 ? random.Next(1, 255) : 255)];
        using var image = new PixelBuffer(37, 23);
        for (var i = 0; i < 37 * 23; i++)
            palette[i < colours ? i : random.Next(colours)].CopyTo(image.Pixels.Slice(i * 4, 4));

        var encoded = Png8Encoder.Encode(image);

        encoded[24].Should().Be((byte)depth, "the bit depth");
        encoded[25].Should().Be((byte)3, "the colour type: a palette");
        var decoded = Skia(encoded);
        var source = image.Pixels;
        for (var i = 0; i < source.Length; i += 4)
        {
            if (source[i + 3] == 0)
                decoded[i + 3].Should().Be((byte)0, $"pixel {i / 4} is transparent");
            else
                decoded.AsSpan(i, 4).ToArray().Should().Equal(source.Slice(i, 4).ToArray());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_photograph_comes_back_as_the_gif_encoders_file_does(bool dither)
    {
        foreach (var name in new[] { "astronaut.png", "coffee.png" })
        {
            using var photo = Photo(name);

            var png8 = Png8Encoder.Encode(photo, dither);

            Skia(png8).Should().Equal(Skia(GifEncoder.Encode(photo, dither)));
            using var full = new MemoryStream();
            PngEncoder.Write(photo, full);
            png8.Length.Should().BeLessThan((int)full.Length, $"{name}: a palette PNG is smaller than the RGB one");
        }
    }

    [Fact]
    public void Beyond_256_colours_alpha_is_none_or_full_and_trns_lists_the_one_transparent_entry()
    {
        using var photo = Photo("chelsea.png");
        for (var y = 0; y < photo.Height; y++)
        {
            var row = photo.Row(y);
            for (var x = 0; x < photo.Width; x++)
                row[x * 4 + 3] = (byte)(x < 40 ? 0 : x < 80 ? 128 : 255);
        }

        var encoded = Png8Encoder.Encode(photo);

        Chunk(encoded, "tRNS").Should().Equal([(byte)0]);
        // Skia reads a transparent GIF pixel as zeros and a PNG one with its palette colour: the colour is compared where it shows.
        var decoded = Skia(encoded);
        var gif = Skia(GifEncoder.Encode(photo));
        for (var i = 0; i < decoded.Length; i += 4)
        {
            decoded[i + 3].Should().Be(photo.Pixels[i + 3] == 0 ? (byte)0 : (byte)255, $"pixel {i / 4}");
            if (decoded[i + 3] != 0)
                decoded.AsSpan(i, 4).ToArray().Should().Equal(gif.AsSpan(i, 4).ToArray());
        }
    }

    [Fact]
    public void Sixteen_bit_pixels_give_the_eight_bit_file()
    {
        using var eight = Photo("coffee.png");
        using var sixteen = new PixelBuffer(eight.Width, eight.Height, PixelFormat.Rgba16);
        var words = MemoryMarshal.Cast<byte, ushort>(sixteen.Pixels);
        for (var i = 0; i < eight.Pixels.Length; i++)
            words[i] = (ushort)(eight.Pixels[i] * 257);

        Png8Encoder.Encode(sixteen).Should().Equal(Png8Encoder.Encode(eight));
    }

    [Fact]
    public void The_pipeline_carries_a_kept_profile_and_writes_the_same_file_to_a_stream()
    {
        var source = File.ReadAllBytes(Path.Combine(Icc, "chart-AdobeCompat-v4.png"));
        using var kept = ImagePipeline.Load(source, new ImagingOptions { ColorProfile = ColorProfileHandling.Keep });
        using var converted = ImagePipeline.Load(source);

        EmbeddedProfiles.FromPng(kept.EncodePng8())!.Data.Should().Equal(EmbeddedProfiles.FromPng(source)!.Data);
        EmbeddedProfiles.FromPng(converted.EncodePng8()).Should().BeNull();

        using var output = new MemoryStream();
        converted.EncodePng8To(output, dither: true);
        output.ToArray().Should().Equal(converted.EncodePng8(dither: true));
    }

    [Fact]
    public void A_grey_profile_is_refused()
    {
        using var image = new PixelBuffer(4, 4);

        var write = () => Png8Encoder.Encode(image, profile: IccProfile.Parse(File.ReadAllBytes(Path.Combine(Icc, "Grey-g18.icc"))));

        write.Should().Throw<ArgumentException>();
    }

    // The data of the first chunk of that type.
    private static byte[] Chunk(byte[] png, string type)
    {
        for (var at = 8; at + 8 <= png.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            if (System.Text.Encoding.ASCII.GetString(png, at + 4, 4) == type)
                return png.AsSpan(at + 8, length).ToArray();
            at += 12 + length;
        }

        throw new InvalidOperationException($"No {type} chunk.");
    }

    private static byte[] Skia(byte[] encoded)
    {
        using var data = SKData.CreateCopy(encoded);
        using var codec = SKCodec.Create(data) ?? throw new InvalidOperationException("Skia cannot read the bytes.");
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        codec.GetPixels(info, bitmap.GetPixels()).Should().Be(SKCodecResult.Success);
        var pixels = new byte[info.BytesSize];
        Marshal.Copy(bitmap.GetPixels(), pixels, 0, pixels.Length);
        return pixels;
    }

    private static PixelBuffer Photo(string name) => PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Photographs, name)));
}
