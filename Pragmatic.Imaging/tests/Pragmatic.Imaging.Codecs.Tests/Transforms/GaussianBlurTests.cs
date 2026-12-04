using Pragmatic.Imaging.Codecs.Transforms;
using Xunit;

namespace Pragmatic.Imaging.Codecs.Tests.Transforms;

/// <summary>
///     The blur's kernel is the one the <c>image</c> crate builds (its pixel parity with the native library
///     is tested in Pragmatic.Imaging.Tests), a flat image stays flat, and a sigma the crate would panic
///     on is refused as an argument.
/// </summary>
public class GaussianBlurTests
{
    [Theory]
    [InlineData(0.8f, 3)] // the floor of 3
    [InlineData(1.0f, 5)] // 4.33 truncates to 4, even, so 5
    [InlineData(2.0f, 11)]
    [InlineData(3.0f, 17)]
    public void The_kernel_has_the_crates_size_and_sums_to_one(float sigma, int size)
    {
        var kernel = GaussianBlur.Kernel(sigma);

        Assert.Equal(size, kernel.Length);
        Assert.Equal(1f, kernel.Sum(), 4);
        Assert.Equal(kernel[0], kernel[^1]); // symmetric
    }

    // The output's SHA-256 as the kernel on the heap made it, before #1015 moved it to the stack or the pool. Sigma 40 takes
    // 265 taps, past the 256 the stack holds.
    [Theory]
    [InlineData(0.8f, "961A7CE83880564DC793E06B0EA115B42A0E43A007C530CA76D39751093AFCB5")]
    [InlineData(2f, "A83571EDFFA3730C2432F3122E978A3B932D131C0339AFBCDF58FB1893542071")]
    [InlineData(40f, "784345CF3387AC1F5B34D6BC5CF2E0C6C5540B15B3180EF384928DF9A59F4ECC")]
    public void A_blur_is_byte_for_byte_what_it_was(float sigma, string sha256)
    {
        using var image = Pattern();

        using var blurred = GaussianBlur.Blur(image, sigma);

        Assert.Equal(sha256, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(blurred.Pixels)));
    }

    [Theory]
    [InlineData(1f, "384E6A075AAD2C4A1E1010DA0515577BCBD6DB7FE4BEF0F3CD8198B131555058")]
    [InlineData(40f, "91B2F896FFB38C2E663EA1B80BA2E3C753CA97671AB264837463EA3BEC3938B1")]
    public void A_sharpen_is_byte_for_byte_what_it_was(float sigma, string sha256)
    {
        using var image = Pattern();

        using var sharpened = GaussianBlur.Unsharpen(image, sigma, 2, 1.5f);

        Assert.Equal(sha256, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(sharpened.Pixels)));
    }

    [Fact]
    public void A_kernel_past_the_stack_has_the_crates_size_and_sums_to_one()
    {
        var kernel = GaussianBlur.Kernel(40f);

        Assert.Equal(265, kernel.Length);
        Assert.Equal(1f, kernel.Sum(), 4);
    }

    // Edges, gradients and noise over 300 x 7 pixels (wider than the largest kernel), the lower rows translucent so both
    // the straight and the premultiplied paths are taken.
    private static PixelBuffer Pattern()
    {
        var image = new PixelBuffer(300, 7);
        var random = new Random(1015);
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.Row(y);
            for (var x = 0; x < image.Width; x++)
            {
                row[x * 4] = (byte)(x * 255 / 299);
                row[x * 4 + 1] = (byte)(x % 40 < 20 ? 30 : 220);
                row[x * 4 + 2] = (byte)random.Next(256);
                row[x * 4 + 3] = (byte)(y < 4 ? 255 : random.Next(256));
            }
        }

        return image;
    }

    [Fact]
    public void A_flat_image_stays_flat()
    {
        using var image = new PixelBuffer(9, 7);
        image.Pixels.Fill(137);

        using var blurred = GaussianBlur.Blur(image, 2.5f);
        using var sharpened = GaussianBlur.Unsharpen(image, 2.5f, 0);

        Assert.All(blurred.Pixels.ToArray(), b => Assert.Equal(137, b));
        Assert.All(sharpened.Pixels.ToArray(), b => Assert.Equal(137, b));
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void A_sigma_that_is_not_a_positive_number_is_refused(float sigma)
    {
        using var image = new PixelBuffer(4, 4);

        Assert.Throws<ArgumentOutOfRangeException>(() => GaussianBlur.Blur(image, sigma));
        Assert.Throws<ArgumentOutOfRangeException>(() => GaussianBlur.Unsharpen(image, sigma, 1));
    }

    [Fact]
    public void Zero_means_the_default_for_blur_and_is_refused_for_sharpen()
    {
        using var image = new PixelBuffer(4, 4);

        GaussianBlur.Blur(image, 0f).Dispose();
        Assert.Throws<ArgumentOutOfRangeException>(() => GaussianBlur.Unsharpen(image, 0f, 1));
    }
}
