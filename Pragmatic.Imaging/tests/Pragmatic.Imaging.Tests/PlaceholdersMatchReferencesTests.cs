using System.Text.Json;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Analysis;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     BlurHash and ThumbHash against their reference implementations over the test images the two repositories publish
///     (References/Placeholders, <c>scripts/visual-references.py placeholders</c>), and a copy of the flower with an alpha
///     ramp for ThumbHash's transparency; every input is the 8-bit RGBA the oracles were given. BlurHash's strings are the
///     specification's (the Python port of the Swift reference encoder), its decoded pixels the npm decoder's; ThumbHash's
///     bytes and pixels are evanw's JavaScript's, run by Node. Tolerance: none, with one exception stated where it is taken.
/// </summary>
public class PlaceholdersMatchReferencesTests
{
    private static readonly string Placeholders = Path.Combine(AppContext.BaseDirectory, "References", "Placeholders");
    private static readonly string[] Names = ["pic1", "pic2", "pic3", "pic4", "pic5", "pic6", "flower", "flower-alpha"];

    public static TheoryData<string, int, int> BlurHashCases()
    {
        var data = new TheoryData<string, int, int>();
        foreach (var name in Names)
        {
            data.Add(name, 4, 3);
            data.Add(name, 9, 9);
            data.Add(name, 1, 1);
        }

        return data;
    }

    public static TheoryData<string> Images() => new(Names);

    [Theory]
    [MemberData(nameof(BlurHashCases))]
    public void A_blurhash_is_the_reference_string(string name, int x, int y)
    {
        using var image = Image(name);

        BlurHash.Encode(image, x, y).Should().Be(Reference(name).GetProperty("blurhash").GetProperty($"{x}x{y}").GetString());
    }

    [Theory]
    [MemberData(nameof(BlurHashCases))]
    public void A_blurhash_decodes_to_the_reference_pixels(string name, int x, int y)
    {
        var hash = Reference(name).GetProperty("blurhash").GetProperty($"{x}x{y}").GetString()!;
        using var expected = Image($"{name}-blurhash-{x}x{y}");

        using var decoded = BlurHash.Decode(hash, 32, 32);

        decoded.Pixels.ToArray().Should().Equal(expected.Pixels.ToArray());
    }

    [Theory]
    [MemberData(nameof(BlurHashCases))]
    public void Where_the_largest_component_is_positive_the_blurhash_is_also_the_typescript_string(string name, int x, int y)
    {
        // The TypeScript encoder takes the largest signed AC value as the maximum, the specification the largest magnitude;
        // where the two references agree, this agrees with both.
        var reference = Reference(name);
        var specification = reference.GetProperty("blurhash").GetProperty($"{x}x{y}").GetString();
        var typeScript = reference.GetProperty("blurhashTypeScript").GetProperty($"{x}x{y}").GetString();
        if (specification != typeScript)
            return;
        using var image = Image(name);

        BlurHash.Encode(image, x, y).Should().Be(typeScript);
    }

    [Theory]
    [MemberData(nameof(Images))]
    public void A_thumbhash_is_the_reference_bytes(string name)
    {
        using var image = Image($"{name}-100");
        var expected = Convert.FromBase64String(Reference(name).GetProperty("thumbhash").GetProperty("hash").GetString()!);

        var actual = ThumbHash.Encode(image);

        if (name != "pic4")
        {
            actual.Should().Equal(expected);
            return;
        }

        // pic4 is one flat colour: every channel's scale quantizes to 0, so its AC nibbles are rounding noise that no decoder
        // reads (each is multiplied by that scale), and the noise is the cosine's last bit, which V8's and .NET's differ in.
        // The header is the reference's, and the image decodes to the reference's pixels.
        actual.AsSpan(0, 5).ToArray().Should().Equal(expected.AsSpan(0, 5).ToArray());
        ((actual[2] << 16 | actual[1] << 8 | actual[0]) >> 18 & 31).Should().Be(0, "the luminance scale");
        ((actual[4] << 8 | actual[3]) >> 3 & 63).Should().Be(0, "the P scale");
        ((actual[4] << 8 | actual[3]) >> 9 & 63).Should().Be(0, "the Q scale");
        using var decoded = ThumbHash.Decode(actual);
        using var reference = Image("pic4-thumbhash");
        decoded.Pixels.ToArray().Should().Equal(reference.Pixels.ToArray());
    }

    [Theory]
    [MemberData(nameof(Images))]
    public void A_thumbhash_decodes_to_the_reference_pixels_colour_and_ratio(string name)
    {
        var reference = Reference(name).GetProperty("thumbhash");
        var hash = Convert.FromBase64String(reference.GetProperty("hash").GetString()!);
        using var expected = Image($"{name}-thumbhash");

        using var decoded = ThumbHash.Decode(hash);

        (decoded.Width, decoded.Height).Should().Be((expected.Width, expected.Height));
        decoded.Pixels.ToArray().Should().Equal(expected.Pixels.ToArray());
        var average = ThumbHash.AverageColour(hash);
        var expectedAverage = reference.GetProperty("average");
        average.Red.Should().Be(expectedAverage.GetProperty("r").GetDouble());
        average.Green.Should().Be(expectedAverage.GetProperty("g").GetDouble());
        average.Blue.Should().Be(expectedAverage.GetProperty("b").GetDouble());
        average.Alpha.Should().Be(expectedAverage.GetProperty("a").GetDouble());
        ThumbHash.ApproximateAspectRatio(hash).Should().Be(reference.GetProperty("aspectRatio").GetDouble());
    }

    [Fact]
    public void The_pipeline_hashes_a_reduced_copy_and_decodes_to_a_new_pipeline()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Photographs", "chelsea.png"));
        using var photo = PngDecoder.Decode(bytes);
        using var reduced = Codecs.Transforms.Resampler.Resize(photo, 100, 67);
        using var pipeline = ImagePipeline.Load(bytes);

        pipeline.BlurHash().Should().Be(BlurHash.Encode(reduced));
        pipeline.ThumbHash().Should().Equal(ThumbHash.Encode(reduced));
        (pipeline.Width, pipeline.Height).Should().Be((451u, 300u), "hashing leaves the image as it was");

        using var fromBlurHash = ImagePipeline.FromBlurHash(pipeline.BlurHash(), 40, 30);
        using var blurred = BlurHash.Decode(pipeline.BlurHash(), 40, 30);
        PngDecoder.Decode(fromBlurHash.Encode()).Pixels.ToArray().Should().Equal(blurred.Pixels.ToArray());
        using var fromThumbHash = ImagePipeline.FromThumbHash(pipeline.ThumbHash());
        using var thumb = ThumbHash.Decode(pipeline.ThumbHash());
        PngDecoder.Decode(fromThumbHash.Encode()).Pixels.ToArray().Should().Equal(thumb.Pixels.ToArray());
    }

    [Fact]
    public void An_argument_outside_its_range_is_refused()
    {
        using var image = new PixelBuffer(101, 10);

        Assert.Throws<ArgumentOutOfRangeException>(() => BlurHash.Encode(image, 0, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => BlurHash.Encode(image, 4, 10));
        Assert.Throws<ArgumentException>(() => BlurHash.Decode("L00000"));
        Assert.Throws<ArgumentException>(() => BlurHash.Decode("00\"000"));
        Assert.Throws<ArgumentException>(() => BlurHash.Decode("0000"));
        Assert.Throws<ArgumentOutOfRangeException>(() => BlurHash.Decode("00JHjm", 32, 32, 0));
        Assert.Throws<ArgumentException>(() => ThumbHash.Encode(image));
        Assert.Throws<ArgumentException>(() => ThumbHash.Decode([1, 2, 3]));
    }

    private static JsonElement Reference(string name)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(Placeholders, "placeholders.json")));
        return json.RootElement.GetProperty(name).Clone();
    }

    private static PixelBuffer Image(string name) => PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Placeholders, name + ".png")));
}
