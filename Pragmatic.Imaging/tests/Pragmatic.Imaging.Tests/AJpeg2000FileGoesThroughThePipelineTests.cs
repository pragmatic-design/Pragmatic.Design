using System.Text;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Pnm;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     JPEG 2000 through the public API: a JP2 file and a bare codestream recognised from their bytes, loaded to the pixels
///     OpenJPEG decoded them to (its palette, opacity and sYCC applied for a JP2 file), named by its extensions, and refused
///     as a format to write.
/// </summary>
public class AJpeg2000FileGoesThroughThePipelineTests
{
    private static string Reference(string name) => Path.Combine(AppContext.BaseDirectory, "References", "Jpeg2000", name);

    [Theory]
    [InlineData("rgb-jp2.jp2")]
    [InlineData("rgb-reversible.j2k")]
    public void A_jp2_file_and_a_codestream_are_recognised_with_their_size(string file)
    {
        var info = ImageInfo.FromBytes(File.ReadAllBytes(Reference(file)));

        info.Format.Should().Be(ImageFormat.Jpeg2000);
        using var expected = PnmDecoder.Decode(File.ReadAllBytes(Reference(Path.ChangeExtension(file, ".ppm"))));
        info.Width.Should().Be((uint)expected.Width);
        info.Height.Should().Be((uint)expected.Height);
    }

    [Theory]
    [InlineData("rgb-jp2.jp2", 0)]
    [InlineData("rgb-reversible.j2k", 0)]
    [InlineData("palette-jp2.jp2", 0)]
    [InlineData("sycc-jp2.jp2", 1)]
    public void Loaded_it_has_the_colours_openjpeg_decoded(string file, int tolerance)
    {
        using var pipeline = ImagePipeline.Load(File.ReadAllBytes(Reference(file)));
        using var image = PngDecoder.Decode(pipeline.Encode(ImageFormat.Png));
        using var expected = PnmDecoder.Decode(File.ReadAllBytes(Reference(Path.ChangeExtension(file, ".ppm"))));

        image.Width.Should().Be(expected.Width);
        image.Height.Should().Be(expected.Height);
        var worst = 0;
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.Row(y);
            var want = expected.Row(y);
            for (var i = 0; i < row.Length; i++)
                worst = Math.Max(worst, Math.Abs(row[i] - want[i]));
        }

        worst.Should().BeLessThanOrEqualTo(tolerance);
    }

    [Fact]
    public void Its_opacity_becomes_alpha()
    {
        using var pipeline = ImagePipeline.Load(File.ReadAllBytes(Reference("rgba-jp2.jp2")));
        using var image = PngDecoder.Decode(pipeline.Encode(ImageFormat.Png));
        var (width, height, expected) = ReadPam(File.ReadAllBytes(Reference("rgba-jp2.pam")));

        image.Width.Should().Be(width);
        image.Height.Should().Be(height);
        image.Format.Should().Be(PixelFormat.Rgba8);
        image.Pixels.ToArray().Should().Equal(expected);
    }

    [Fact]
    public void It_is_refused_as_a_format_to_write()
    {
        using var pipeline = ImagePipeline.Load(File.ReadAllBytes(Reference("rgb-jp2.jp2")));

        var encode = () => pipeline.Encode(ImageFormat.Jpeg2000);

        encode.Should().Throw<ImagingException>().Which.Reason.Should().Be(ImagingError.UnsupportedFormat);
    }

    [Theory]
    [InlineData(".jp2")]
    [InlineData("J2K")]
    [InlineData("j2c")]
    [InlineData("jpc")]
    [InlineData("jpx")]
    [InlineData("jpf")]
    public void Its_extensions_name_it(string extension)
    {
        ImageFormats.FromExtension(extension).Should().Be(ImageFormat.Jpeg2000);
        ImageFormats.ToExtension(ImageFormat.Jpeg2000).Should().Be(".jp2");
    }

    // A PAM of RGB_ALPHA tuples of a byte each: the header's lines up to ENDHDR, then the samples.
    private static (int Width, int Height, byte[] Samples) ReadPam(byte[] pam)
    {
        var end = pam.AsSpan().IndexOf("ENDHDR\n"u8) + "ENDHDR\n".Length;
        int width = 0, height = 0;
        foreach (var line in Encoding.ASCII.GetString(pam, 0, end).Split('\n'))
        {
            var parts = line.Split(' ');
            if (parts[0] == "WIDTH")
                width = int.Parse(parts[1]);
            else if (parts[0] == "HEIGHT")
                height = int.Parse(parts[1]);
            else if (parts[0] is "DEPTH" or "MAXVAL")
                parts[1].Should().Be(parts[0] == "DEPTH" ? "4" : "255");
        }

        return (width, height, pam[end..]);
    }
}
