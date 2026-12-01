using System.Runtime.InteropServices;
using System.Text.Json;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Analysis;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The histograms against NumPy's counts, and the hashes against the ImageHash package's, of each photograph
///     (References/Analysis, <c>scripts/visual-references.py analysis</c>). Tolerances, measured: the histograms and the
///     perceptual hash exact; the difference hash within one bit, as astronaut's differs by one where Pillow's Lanczos and
///     this one round a near tie apart. Then what the hashes are for: near-duplicates of a photograph (resized, recompressed,
///     retouched, cropped by 3% a side) stay within <see cref="NearDuplicate" /> bits of its perceptual hash, measured at most
///     12; the other photographs are further, measured at least 30.
/// </summary>
public class AnalysisMatchesReferencesTests
{
    private const int NearDuplicate = 16;

    private static readonly string Photographs = Path.Combine(AppContext.BaseDirectory, "References", "Photographs");
    private static readonly string Analysis = Path.Combine(AppContext.BaseDirectory, "References", "Analysis");
    private static readonly string[] Names = ["astronaut.png", "chelsea.png", "coffee.png", "rocket.png"];

    public static TheoryData<string> Photos() => new(Names);

    [Theory]
    [MemberData(nameof(Photos))]
    public void The_histograms_are_numpys_counts(string name)
    {
        using var photo = Photo(name);
        var reference = Reference(name);

        var histogram = ImageHistogram.Of(photo);

        histogram.Red.Should().Equal(Counts(reference, "red"));
        histogram.Green.Should().Equal(Counts(reference, "green"));
        histogram.Blue.Should().Equal(Counts(reference, "blue"));
        histogram.Alpha.Should().Equal(Counts(reference, "alpha"));
        histogram.Luma.Should().Equal(Counts(reference, "luma"));
    }

    [Theory]
    [MemberData(nameof(Photos))]
    public void The_hashes_are_imagehashs(string name)
    {
        using var photo = Photo(name);
        var reference = Reference(name);

        PerceptualHash.Dct(photo).ToString("x16").Should().Be(reference.GetProperty("phash").GetString());
        PerceptualHash.Distance(PerceptualHash.Difference(photo), Convert.ToUInt64(reference.GetProperty("dhash").GetString(), 16))
            .Should().BeLessThanOrEqualTo(1);
    }

    [Theory]
    [MemberData(nameof(Photos))]
    public void Near_duplicates_are_within_the_threshold_and_other_photographs_beyond_it(string name)
    {
        using var photo = Photo(name);
        var hash = PerceptualHash.Dct(photo);

        foreach (var (label, variant) in Variants(photo))
        {
            using (variant)
                PerceptualHash.Distance(hash, PerceptualHash.Dct(variant)).Should().BeLessThanOrEqualTo(NearDuplicate, $"{name}, {label}");
        }

        foreach (var other in Names.Where(n => n != name))
        {
            using var image = Photo(other);
            PerceptualHash.Distance(hash, PerceptualHash.Dct(image)).Should().BeGreaterThan(NearDuplicate, $"{name} against {other}");
        }
    }

    [Fact]
    public void The_dominant_colours_are_the_ones_an_image_is_made_of_in_their_shares()
    {
        // Half red, three tenths teal, a fifth cream, each with noise of up to three steps; and a transparent band that
        // counts for nothing.
        Rgba[] colours = [new(200, 30, 40), new(20, 140, 150), new(240, 230, 200)];
        using var image = new PixelBuffer(100, 120);
        var random = new Random(986);
        for (var y = 0; y < 120; y++)
        {
            for (var x = 0; x < 100; x++)
            {
                var pixel = image.Pixels.Slice((y * 100 + x) * 4, 4);
                if (y >= 100)
                {
                    pixel.Clear();
                    continue;
                }

                var c = colours[x < 50 ? 0 : x < 80 ? 1 : 2];
                pixel[0] = (byte)(c.R + random.Next(-3, 4));
                pixel[1] = (byte)(c.G + random.Next(-3, 4));
                pixel[2] = (byte)(c.B + random.Next(-3, 4));
                pixel[3] = 255;
            }
        }

        var dominant = DominantColours.Of(image, 3);

        dominant.Should().HaveCount(3);
        double[] shares = [0.5, 0.3, 0.2];
        for (var k = 0; k < 3; k++)
        {
            dominant[k].Share.Should().BeApproximately(shares[k], 0.001);
            Math.Abs(dominant[k].Colour.R - colours[k].R).Should().BeLessThanOrEqualTo(1, $"colour {k}");
            Math.Abs(dominant[k].Colour.G - colours[k].G).Should().BeLessThanOrEqualTo(1, $"colour {k}");
            Math.Abs(dominant[k].Colour.B - colours[k].B).Should().BeLessThanOrEqualTo(1, $"colour {k}");
        }
    }

    [Fact]
    public void An_image_with_nothing_visible_has_no_dominant_colour()
    {
        using var image = new PixelBuffer(8, 8);
        image.Pixels.Clear();

        DominantColours.Of(image).Should().BeEmpty();
    }

    [Fact]
    public void Sixteen_bit_pixels_give_the_eight_bit_results()
    {
        using var eight = Photo("coffee.png");
        using var sixteen = new PixelBuffer(eight.Width, eight.Height, PixelFormat.Rgba16);
        var words = MemoryMarshal.Cast<byte, ushort>(sixteen.Pixels);
        for (var i = 0; i < eight.Pixels.Length; i++)
            words[i] = (ushort)(eight.Pixels[i] * 257);

        ImageHistogram.Of(sixteen).Luma.Should().Equal(ImageHistogram.Of(eight).Luma);
        PerceptualHash.Dct(sixteen).Should().Be(PerceptualHash.Dct(eight));
        PerceptualHash.Difference(sixteen).Should().Be(PerceptualHash.Difference(eight));
        DominantColours.Of(sixteen).Should().Equal(DominantColours.Of(eight));
    }

    [Fact]
    public void The_pipeline_answers_as_the_core_does()
    {
        var bytes = File.ReadAllBytes(Path.Combine(Photographs, "chelsea.png"));
        using var photo = PngDecoder.Decode(bytes);
        using var pipeline = ImagePipeline.Load(bytes);

        pipeline.Histogram().Luma.Should().Equal(ImageHistogram.Of(photo).Luma);
        pipeline.DominantColours(4).Should().Equal(DominantColours.Of(photo, 4));
        pipeline.PerceptualHash().Should().Be(PerceptualHash.Dct(photo));
        pipeline.DifferenceHash().Should().Be(PerceptualHash.Difference(photo));
    }

    [Fact]
    public void A_difference_bit_is_set_only_where_a_pixel_is_strictly_brighter_than_its_left_neighbour()
    {
        // ImageHash: pixels[:, 1:] > pixels[:, :-1]. A flat image has no bit set; one brightening to the right has all 64.
        using var flat = new PixelBuffer(90, 80);
        flat.Pixels.Fill(128);
        using var ramp = new PixelBuffer(90, 80);
        for (var y = 0; y < 80; y++)
        {
            for (var x = 0; x < 90; x++)
                ramp.Pixels.Slice((y * 90 + x) * 4, 4).Fill((byte)(x * 2 + 40));
        }

        PerceptualHash.Difference(flat).Should().Be(0UL);
        PerceptualHash.Difference(ramp).Should().Be(ulong.MaxValue);
    }

    [Fact]
    public void The_distance_counts_the_bits_that_differ()
    {
        PerceptualHash.Distance(0, 0).Should().Be(0);
        PerceptualHash.Distance(0, ulong.MaxValue).Should().Be(64);
        PerceptualHash.Distance(0b1011, 0b0110).Should().Be(3);
    }

    [Fact]
    public void A_count_outside_its_range_is_refused()
    {
        using var image = new PixelBuffer(4, 4);

        Assert.Throws<ArgumentOutOfRangeException>(() => DominantColours.Of(image, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => DominantColours.Of(image, 256));
    }

    private static IEnumerable<(string Label, PixelBuffer Image)> Variants(PixelBuffer photo)
    {
        yield return ("resized to 60%", Resampler.Resize(photo, photo.Width * 3 / 5, photo.Height * 3 / 5));
        using (var output = new MemoryStream())
        {
            JpegEncoder.Write(photo, output, quality: 50);
            yield return ("JPEG at 50", JpegDecoder.Decode(output.ToArray()));
        }

        var brighter = PixelGeometry.Crop(photo, 0, 0, photo.Width, photo.Height);
        PixelAdjustments.Brightness(brighter, 20);
        yield return ("brightness +20", brighter);
        var contrast = PixelGeometry.Crop(photo, 0, 0, photo.Width, photo.Height);
        PixelAdjustments.Contrast(contrast, 15);
        yield return ("contrast +15", contrast);
        yield return ("3% cropped from each side",
            PixelGeometry.Crop(photo, photo.Width * 3 / 100, photo.Height * 3 / 100, photo.Width * 94 / 100, photo.Height * 94 / 100));
    }

    private static int[] Counts(JsonElement reference, string channel) => reference.GetProperty(channel).EnumerateArray().Select(e => e.GetInt32()).ToArray();

    private static JsonElement Reference(string name)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(Analysis, "analysis.json")));
        return json.RootElement.GetProperty(name).Clone();
    }

    private static PixelBuffer Photo(string name) => PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Photographs, name)));
}
