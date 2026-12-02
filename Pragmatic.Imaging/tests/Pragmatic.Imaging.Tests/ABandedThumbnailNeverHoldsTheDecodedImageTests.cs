using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     A JPEG thumbnail is made from rows (#988): the only pixel buffer the load rents is the thumbnail's own, at either of two image heights,
///     so the pixel memory a load takes does not grow with the image. The whole-image path, measured the same way, rents the decoded image,
///     which shows the reading sees what it is meant to.
/// </summary>
/// <remarks>
///     <para>
///         Pixel buffers come from <see cref="NativeBufferPool" />, whose count of bytes ever rented only grows, so a buffer rented and given
///         back inside the call still shows. Out of the parallel run, so no other test's image lands between two readings.
///     </para>
///     <para>
///         What this does not count: the decoder's component planes and the stages' rows, rented from the managed array pool. That the planes
///         are three rows of MCUs tall at any image height is <c>JpegBandedDecodeTests</c>' to show, in the codecs' tests.
///     </para>
/// </remarks>
[Collection(nameof(ABandedThumbnailNeverHoldsTheDecodedImageTests))]
[CollectionDefinition(nameof(ABandedThumbnailNeverHoldsTheDecodedImageTests), DisableParallelization = true)]
public sealed class ABandedThumbnailNeverHoldsTheDecodedImageTests
{
    private const int Width = 1600;

    // 1000 wide needs the full-size decode and the kernel alone; 60 wide decodes at an eighth and halves once before the kernel.
    [Theory]
    [InlineData(1000u)]
    [InlineData(60u)]
    public void The_pixels_rented_are_the_thumbnails_at_either_height(uint box)
    {
        foreach (var height in (int[])[1200, 2400])
        {
            var jpeg = Jpeg(Width, height);

            var before = NativeBufferPool.RentedBytes;
            using var thumbnail = ImagePipeline.LoadThumbnail(jpeg, box, 100_000);
            var rented = NativeBufferPool.RentedBytes - before;

            rented.Should().Be((long)thumbnail.Width * thumbnail.Height * 4, $"{Width} x {height} into {box} wide");
        }
    }

    [Theory]
    [InlineData(1000u)]
    [InlineData(60u)]
    public void A_jpeg_thumbnail_written_as_a_jpeg_rents_no_pixels_at_either_height(uint box)
    {
        // Decode, resize and encode in one pass: the resize's rows go to the encoder, and no pixel buffer is rented at all.
        foreach (var height in (int[])[1200, 2400])
        {
            var jpeg = Jpeg(Width, height);

            var before = NativeBufferPool.RentedBytes;
            var file = ImageConverter.Thumbnail(jpeg, box, 100_000, ImageFormat.Jpeg);
            var rented = NativeBufferPool.RentedBytes - before;

            rented.Should().Be(0, $"{Width} x {height} into {box} wide");
            file.Length.Should().BeGreaterThan(0);
        }
    }

    [Fact]
    public void A_jpeg_thumbnail_with_an_orientation_to_apply_rents_the_thumbnail()
    {
        // The control: orientation 6 turns the thumbnail, which takes the whole of it, so this file is not written in one pass.
        var jpeg = Exif.OrientedImages.WithOrientation(Jpeg(Width, 1200), 6);

        var before = NativeBufferPool.RentedBytes;
        ImageConverter.Thumbnail(jpeg, 1000, 100_000, ImageFormat.Jpeg);
        var rented = NativeBufferPool.RentedBytes - before;

        rented.Should().BeGreaterThanOrEqualTo(1000L * 750 * 4);
    }

    [Fact]
    public void The_whole_image_path_rents_the_decoded_image()
    {
        var jpeg = Jpeg(Width, 1200);

        var before = NativeBufferPool.RentedBytes;
        using var thumbnail = ImagePipeline.Load(jpeg).Thumbnail(1000, 100_000);
        var rented = NativeBufferPool.RentedBytes - before;

        rented.Should().BeGreaterThanOrEqualTo((long)Width * 1200 * 4);
    }

    /// <summary>A gradient with a diagonal pattern, encoded by the managed encoder: content enough for every block to carry coefficients.</summary>
    private static byte[] Jpeg(int width, int height)
    {
        using var image = new PixelBuffer(width, height);
        for (var y = 0; y < height; y++)
        {
            var row = image.Row(y);
            for (var x = 0; x < width; x++)
            {
                row[x * 4] = (byte)(x * 255 / width);
                row[x * 4 + 1] = (byte)(y * 255 / height);
                row[x * 4 + 2] = (byte)((x + y) * 7);
                row[x * 4 + 3] = 255;
            }
        }

        using var output = new MemoryStream();
        JpegEncoder.Write(image, output, 90);
        return output.ToArray();
    }
}
