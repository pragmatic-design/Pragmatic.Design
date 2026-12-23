using ImageMagick;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Avif;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The managed AV1 encoder against an independent decoder: ImageMagick, through libheif, must open what it writes, at
///     its size, and decode the samples the encoder reconstructed while it wrote them. A single symbol the two read
///     differently desynchronises the rest of the tile, and an off-by-one in the reconstruction spreads through every
///     prediction after it; either shows here as luma far from the encoder's own.
/// </summary>
public class TheManagedAvifEncoderIsDecodedTests
{
    // Noise in every block makes the encoder split down to 8×8; without it, the gradients are coded in 16×16 and 32×32
    // blocks, whose transforms are another code path. From about a megapixel the frame is cut into tiles coded at the
    // same time, each blind to its neighbours: a wide frame, a tall one, a square one, and one under a megapixel cut all
    // the same because it is wider than a tile may be (4,096 samples).
    [Theory]
    [InlineData(2048, 520, 80, 20)]
    [InlineData(520, 2048, 80, 20)]
    [InlineData(1100, 1100, 80, 1)]
    [InlineData(4200, 64, 80, 1)]
    [InlineData(64, 64, 80, 20)]
    [InlineData(100, 70, 80, 20)]
    [InlineData(8, 8, 80, 20)]
    [InlineData(129, 200, 80, 20)]
    [InlineData(200, 136, 30, 20)]
    [InlineData(200, 136, 95, 20)]
    [InlineData(200, 136, 50, 0)]
    [InlineData(200, 136, 90, 1)]
    public void Imagemagick_decodes_the_samples_the_encoder_reconstructed(int width, int height, int quality, int noise)
    {
        using var image = Textured(width, height, noise);

        var reconstruction = new byte[width * height];
        var file = AvifEncoder.Encode(image, quality, reconstruction);

        using var magick = new MagickImage(file);
        ((int)magick.Width, (int)magick.Height).Should().Be((width, height));
        magick.Format.Should().Be(MagickFormat.Avif);
        magick.Depth = 8;
        var rgba = magick.ToByteArray(MagickFormat.Rgba);
        // The luma of the decoded RGB is the decoded Y whatever the chroma did, as long as no channel clipped: BT.601
        // full range, the matrix the sequence header declares.
        var compared = 0;
        var worst = 0.0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = ((y * width) + x) * 4;
                if (Clipped(rgba[i]) || Clipped(rgba[i + 1]) || Clipped(rgba[i + 2]))
                    continue;
                var luma = (0.299 * rgba[i]) + (0.587 * rgba[i + 1]) + (0.114 * rgba[i + 2]);
                worst = Math.Max(worst, Math.Abs(luma - reconstruction[(y * width) + x]));
                compared++;
            }
        }

        compared.Should().BeGreaterThan(width * height / 2);
        worst.Should().BeLessThan(1.5);
    }

    // Chroma predicted from luma reads the luma the decoder rebuilt, and an error in it stays in the chroma, which the
    // luma above never shows. The decoder upsamples chroma by repeating each sample over its 2×2 pixels, so the decoded
    // RGB of the four, back to Cb and Cr and averaged, is the decoded chroma sample, give or take the RGB's rounding.
    [Theory]
    [InlineData("astronaut", 60)]
    [InlineData("chelsea", 100)]
    [InlineData("coffee", 100)]
    [InlineData("rocket", 160)]
    public void Imagemagick_decodes_the_chroma_the_encoder_reconstructed(string photograph, int qIndex)
    {
        using var source = new MagickImage(Path.Combine(AppContext.BaseDirectory, "References", "Photographs", photograph + ".png"));
        source.Depth = 8;
        var width = (int)source.Width;
        var height = (int)source.Height;
        using var image = new PixelBuffer(width, height);
        source.ToByteArray(MagickFormat.Rgba).CopyTo(image.Pixels);
        var chromaWidth = (width + 1) >> 1;
        var chromaHeight = (height + 1) >> 1;
        var reconstruction = new byte[chromaWidth * chromaHeight * 2];

        var file = AvifEncoder.EncodeAtQIndex(image, qIndex, null, reconstruction);

        using var magick = new MagickImage(file);
        magick.Depth = 8;
        var rgba = magick.ToByteArray(MagickFormat.Rgba);
        var compared = 0;
        var worst = 0.0;
        for (var cy = 0; cy < height / 2; cy++)
        {
            for (var cx = 0; cx < width / 2; cx++)
            {
                double cb = 0, cr = 0;
                var clipped = false;
                for (var i = 0; i < 4; i++)
                {
                    var at = (((((2 * cy) + (i >> 1)) * width) + (2 * cx) + (i & 1)) * 4);
                    double r = rgba[at], g = rgba[at + 1], b = rgba[at + 2];
                    clipped |= Clipped(rgba[at]) || Clipped(rgba[at + 1]) || Clipped(rgba[at + 2]);
                    cb += (-0.168736 * r) - (0.331264 * g) + (0.5 * b) + 128;
                    cr += (0.5 * r) - (0.418688 * g) - (0.081312 * b) + 128;
                }

                if (clipped)
                    continue;
                var u = reconstruction[(cy * chromaWidth) + cx];
                var v = reconstruction[(chromaWidth * chromaHeight) + (cy * chromaWidth) + cx];
                worst = Math.Max(worst, Math.Max(Math.Abs((cb / 4) - u), Math.Abs((cr / 4) - v)));
                compared++;
            }
        }

        compared.Should().BeGreaterThan(width * height / 8);
        worst.Should().BeLessThan(1.0);
    }

    // The alpha is a second AV1 picture, monochrome, in an auxiliary item: libheif must find it and decode the same samples
    // the managed decoder does, and those must be the source's alpha within the loss of the quantizer, which codes the one
    // plane of alpha at the colour's quantizer: no worse, by PSNR, than the colour's luma in the same file. Tiles and the
    // 8×8 to 32×32 blocks are reached as for the colour.
    [Theory]
    [InlineData(200, 136, 80)]
    [InlineData(2048, 520, 80)]
    [InlineData(129, 70, 95)]
    [InlineData(64, 64, 30)]
    public void Imagemagick_decodes_the_alpha_the_managed_decoder_reads(int width, int height, int quality)
    {
        using var image = Textured(width, height, 20);
        var pixels = image.Pixels;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
                pixels[(((y * width) + x) * 4) + 3] = (byte)(x < width / 4 ? 0 : Math.Clamp((x * 255 / width) + ((y % 9) * 4), 0, 255));
        }

        var file = AvifEncoder.Encode(image, quality);

        using var managed = AvifDecoder.Decode(file);
        using var magick = new MagickImage(file);
        magick.HasAlpha.Should().BeTrue();
        magick.Depth = 8;
        var rgba = magick.ToByteArray(MagickFormat.Rgba);
        var decoded = managed.Pixels;
        var differing = 0;
        double alphaError = 0, lumaError = 0;
        for (var i = 0; i < rgba.Length; i += 4)
        {
            if (rgba[i + 3] != decoded[i + 3])
                differing++;
            alphaError += Math.Pow(decoded[i + 3] - pixels[i + 3], 2);
            lumaError += Math.Pow(Luma(decoded, i) - Luma(pixels, i), 2);
        }

        differing.Should().Be(0);
        alphaError.Should().BeLessThanOrEqualTo(lumaError);
    }

    private static double Luma(ReadOnlySpan<byte> rgba, int i) => (0.299 * rgba[i]) + (0.587 * rgba[i + 1]) + (0.114 * rgba[i + 2]);

    [Fact]
    public void An_opaque_image_is_written_without_an_alpha_item()
    {
        using var image = Textured(64, 48, 20);

        var file = AvifEncoder.Encode(image, 80);

        System.Text.Encoding.Latin1.GetString(file).Should().NotContain("auxl");
    }

    private static bool Clipped(byte channel) => channel is 0 or 255;

    // A gradient with a hard edge and noise of the given amplitude, so that the blocks have a residual to code and the
    // modes differ.
    private static PixelBuffer Textured(int width, int height, int amplitude)
    {
        var image = new PixelBuffer(width, height);
        var pixels = image.Pixels;
        var seed = 12345u;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                seed = (seed * 1103515245) + 12345;
                var noise = (int)((seed >> 16) % (uint)((2 * amplitude) + 1)) - amplitude;
                var edge = x > width / 3 && y < (2 * height) / 3 ? 60 : 0;
                var i = ((y * width) + x) * 4;
                pixels[i] = (byte)Math.Clamp(30 + (x * 180 / width) + noise + edge, 0, 255);
                pixels[i + 1] = (byte)Math.Clamp(40 + (y * 160 / height) + (noise / 2), 0, 255);
                pixels[i + 2] = (byte)Math.Clamp(90 + edge + (noise / 3), 0, 255);
                pixels[i + 3] = 255;
            }
        }

        return image;
    }
}
