using System.Text.Json;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Analysis;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     Smart crop against libvips's <c>smartcrop</c> (8.18, References/SmartCrop, <c>scripts/visual-references.py smartcrop</c>), on
///     each photograph and three crop sizes. Entropy follows libvips's arithmetic and must pick the same rectangle. Attention
///     scores a 32-pixel copy that libvips makes with its own resampler; where its blurred map has two peaks of nearly one
///     height, a small difference moves the maximum from one to the other, across the image. So the point is held to how
///     libvips itself rates it: its value on libvips's map, against that map's maximum, at least <see cref="AttentionRating" />.
/// </summary>
public class SmartCropMatchesLibvipsTests
{
    // Measured: nine of the twelve land on libvips's own cell (1.0); chelsea's three, where libvips's map peaks twice, rate
    // 0.962 to 0.978.
    private const double AttentionRating = 0.95;

    private static readonly string Photographs = Path.Combine(AppContext.BaseDirectory, "References", "Photographs");
    private static readonly string References = Path.Combine(AppContext.BaseDirectory, "References", "SmartCrop", "smartcrop.json");

    public static TheoryData<string, int> Cases()
    {
        var data = new TheoryData<string, int>();
        foreach (var name in new[] { "astronaut.png", "chelsea.png", "coffee.png", "rocket.png" })
        {
            for (var crop = 0; crop < 3; crop++)
                data.Add(name, crop);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Entropy_picks_libvipss_rectangle(string name, int crop)
    {
        var reference = Crop(name, crop);
        using var photo = Photo(name);

        var found = SmartCrop.Find(photo, reference.GetProperty("width").GetInt32(), reference.GetProperty("height").GetInt32(), SmartCropStrategy.Entropy);

        var expected = reference.GetProperty("entropy");
        found.Should().Be((expected.GetProperty("left").GetInt32(), expected.GetProperty("top").GetInt32()));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Attention_picks_a_point_libvips_rates_near_its_best(string name, int crop)
    {
        var reference = Crop(name, crop);
        using var photo = Photo(name);
        int width = reference.GetProperty("width").GetInt32(), height = reference.GetProperty("height").GetInt32();
        var map = reference.GetProperty("attention").GetProperty("map").EnumerateArray().Select(v => v.GetDouble()).ToArray();

        var centre = SmartCrop.AttentionCentre(photo, width, height);
        var found = SmartCrop.Find(photo, width, height);

        var cellX = Math.Min(31, (int)Math.Round(centre.X * 32.0 / photo.Width));
        var cellY = Math.Min(31, (int)Math.Round(centre.Y * 32.0 / photo.Height));
        var rating = map[cellY * 32 + cellX] / map.Max();
        rating.Should().BeGreaterThanOrEqualTo(AttentionRating, $"ours at cell ({cellX}, {cellY}), libvips at ({reference.GetProperty("attention").GetProperty("x")}, {reference.GetProperty("attention").GetProperty("y")}) px");
        found.Should().Be((Math.Clamp(centre.X - width / 2, 0, photo.Width - width), Math.Clamp(centre.Y - height / 2, 0, photo.Height - height)));
    }

    [Theory]
    [InlineData(SmartCropStrategy.Attention)]
    [InlineData(SmartCropStrategy.Entropy)]
    public void The_pipeline_crops_where_the_core_says(SmartCropStrategy strategy)
    {
        var bytes = File.ReadAllBytes(Path.Combine(Photographs, "coffee.png"));
        using var photo = PngDecoder.Decode(bytes);
        var (left, top) = SmartCrop.Find(photo, 200, 200, strategy);
        using var expected = PixelGeometry.Crop(photo, left, top, 200, 200);
        var (wideWidth, wideHeight) = SmartCrop.LargestOfAspect(600, 400, 16 / 9.0);
        var (wideLeft, wideTop) = SmartCrop.Find(photo, wideWidth, wideHeight, strategy);
        using var expectedWide = PixelGeometry.Crop(photo, wideLeft, wideTop, wideWidth, wideHeight);

        using var square = ImagePipeline.Load(bytes);
        using var wide = ImagePipeline.Load(bytes);
        using var cropped = PngDecoder.Decode(square.SmartCrop(200, 200, strategy).Encode());
        using var croppedWide = PngDecoder.Decode(wide.SmartCrop(16 / 9.0, strategy).Encode());

        cropped.Pixels.ToArray().Should().Equal(expected.Pixels.ToArray());
        (croppedWide.Width, croppedWide.Height).Should().Be((600, 338));
        croppedWide.Pixels.ToArray().Should().Equal(expectedWide.Pixels.ToArray());
    }

    [Theory]
    [InlineData(600, 400, 1.0, 400, 400)]
    [InlineData(600, 400, 16 / 9.0, 600, 338)]
    [InlineData(600, 400, 0.5, 200, 400)]
    [InlineData(400, 600, 4 / 3.0, 400, 300)]
    public void The_largest_crop_of_an_aspect_fills_one_side(int width, int height, double aspect, int expectedWidth, int expectedHeight)
    {
        SmartCrop.LargestOfAspect(width, height, aspect).Should().Be((expectedWidth, expectedHeight));
    }

    [Fact]
    public void A_crop_outside_the_image_is_refused()
    {
        using var image = new PixelBuffer(10, 10);

        Assert.Throws<ArgumentOutOfRangeException>(() => SmartCrop.Find(image, 11, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => SmartCrop.Find(image, 5, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SmartCrop.Find(image, 5, 5, (SmartCropStrategy)7));
        Assert.Throws<ArgumentOutOfRangeException>(() => SmartCrop.LargestOfAspect(10, 10, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SmartCrop.LargestOfAspect(10, 10, double.NaN));
    }

    private static JsonElement Crop(string name, int crop)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(References));
        return json.RootElement.GetProperty(name).GetProperty("crops")[crop].Clone();
    }

    private static PixelBuffer Photo(string name) => PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Photographs, name)));
}
