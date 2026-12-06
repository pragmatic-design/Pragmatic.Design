using System.Text;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Transforms;
using Xunit;

namespace Pragmatic.Imaging.Codecs.Tests;

/// <summary>
///     The kinds of JPEG frame beyond Huffman-coded 8-bit greyscale and YCbCr (#1008): four components, CMYK and YCCK; arithmetic
///     coding; 12-bit samples; three components stored as RGB (#1093). Each file is libjpeg-turbo's (<c>scripts/visual-references.py jpeg-kinds</c>), and each decode is
///     held to an independent one: Skia's where it reads the file, libjpeg-turbo's own <c>djpeg</c> output where Skia does not
///     read the samples as they are. The floor is a PSNR, as in <see cref="JpegDecoderTests" />: two decoders differ by their
///     IDCT rounding and chroma upsampling, and a wrong block, channel or row costs far more than the floor allows. Each kind's
///     floor is about 4 dB under what it measured, so it holds that kind, not the 40 dB of any JPEG.
/// </summary>
public class JpegDecoderReadsEveryKindTests
{
    private static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "References", "Jpeg");

    // CMYK and YCCK: Skia's conversion of an uncalibrated Adobe file, inverted ink times inverted black. 66.3 and 64.3 dB measured
    // (2026-12-02): the same conversion and rounding, the IDCT the only difference. Treating the YCCK file as CMYK fails it.
    [Theory]
    [InlineData("chelsea-cmyk.jpg")]
    [InlineData("chelsea-ycck.jpg")]
    public void A_four_component_jpeg_decodes_to_the_colours_skia_reads(string file) => AgreesWithSkia(file, 60);

    // Three components stored as RGB (#1093). T.81 leaves the colour space to the markers, and every decoder follows libjpeg's
    // rule (default_decompress_parms): a JFIF marker means YCbCr; else an Adobe marker's transform, 0 RGB and 1 YCbCr; else
    // components named R, G and B are RGB. cjpeg -rgb writes the Adobe marker and the names; the other files are it with a
    // marker taken away or put in, each held to what Skia, which is libjpeg-turbo, makes of it. 66.8 dB for the RGB file with and
    // without its marker, 62.3 for it read as YCbCr under a JFIF marker (2026-12-06); RGB samples taken for YCbCr gave 11.2.
    [Fact]
    public void A_jpeg_the_adobe_marker_says_is_rgb_decodes_to_the_colours_skia_reads() => AgreesWithSkia(Read("chelsea-rgb.jpg"), 62);

    [Fact]
    public void Without_a_marker_components_named_r_g_b_are_rgb() =>
        AgreesWithSkia(WithoutSegment(Read("chelsea-rgb.jpg"), 0xEE), 62);

    [Fact]
    public void A_jfif_marker_makes_three_components_ycbcr_whatever_the_adobe_one_says() =>
        AgreesWithSkia(WithJfif(Read("chelsea-rgb.jpg")), 58);

    // A four-component file whose Adobe transform is neither 0 nor 2 is YCCK to libjpeg, which warns and assumes it: 64.3 dB, as
    // the YCCK file itself (2026-12-06); read as CMYK, 12.5.
    [Fact]
    public void An_adobe_transform_other_than_0_or_2_makes_four_components_ycck() =>
        AgreesWithSkia(WithAdobeTransform(Read("chelsea-ycck.jpg"), 1), 60);

    // Arithmetic coding changes how the coefficients are coded, not what they are: the three files decode to the same pixels,
    // 54.2 dB from Skia's (2026-12-02), the IDCT and the chroma upsampling the difference, as for a Huffman file.
    [Theory]
    [InlineData("chelsea-420-arithmetic.jpg")]
    [InlineData("chelsea-420-arithmetic-progressive.jpg")]
    [InlineData("chelsea-420-arithmetic-restart.jpg")]
    public void An_arithmetic_coded_jpeg_decodes_to_the_pixels_skia_reads(string file) => AgreesWithSkia(file, 50);

    // 12-bit samples, brought to 8 by rounding v × 255 / 4095, against djpeg's 12-bit decode brought down the same way: 50.2 dB
    // for both files (2026-12-02), libjpeg-turbo's fixed-point IDCT and its chroma upsampling against these.
    [Theory]
    [InlineData("chelsea-420-12bit.jpg")]
    [InlineData("chelsea-420-12bit-progressive.jpg")]
    public void A_12_bit_jpeg_decodes_to_libjpeg_turbos_samples_rounded_to_8_bits(string file)
    {
        var bytes = File.ReadAllBytes(Path.Combine(Directory, file));
        Assert.True(JpegDecoder.CanDecode(bytes), $"{file}: CanDecode says no.");
        var (expected, width, height) = TwelveBitPpm(Path.Combine(Directory, file[..^4] + ".djpeg.ppm"));

        using var decoded = JpegDecoder.Decode(bytes);

        Assert.Equal((width, height), (decoded.Width, decoded.Height));
        var psnr = Psnr(decoded.Pixels, expected);
        Assert.True(psnr > 46, $"{file}: PSNR against djpeg's decode is {psnr:F1} dB.");
    }

    // A reduced decode of every kind, against its full decode shrunk by the exact kernel, as JpegScaledDecodeTests holds a
    // Huffman file: the 12-bit path averages its blocks, the others transform them reduced. The measure follows the scale, not the
    // kind (2026-12-02): about 32 dB at a half, 34 to 35 at a quarter, 27.4 to 27.6 at an eighth, where 26 × 19 samples leave
    // the two low-pass filters little in common. Each floor is 3 dB under its scale's lowest.
    [Theory]
    [MemberData(nameof(KindsAtEveryScale))]
    public void Every_kind_decodes_reduced_close_to_its_full_decode_resized(string file, JpegScale scale)
    {
        var bytes = File.ReadAllBytes(Path.Combine(Directory, file));

        using var reduced = JpegDecoder.Decode(bytes, scale);
        using var full = JpegDecoder.Decode(bytes);
        using var resized = Resampler.Resize(full, reduced.Width, reduced.Height, ResizeFilter.Lanczos3, exact: true);

        Assert.Equal((JpegFrame.Scaled(full.Width, scale), JpegFrame.Scaled(full.Height, scale)), (reduced.Width, reduced.Height));
        var psnr = Psnr(reduced.Pixels, resized.Pixels);
        var floor = scale switch { JpegScale.Half => 29, JpegScale.Quarter => 31, _ => 24 };
        Assert.True(psnr > floor, $"{file} at {scale}: PSNR against the resized full decode is {psnr:F1} dB.");
    }

    public static TheoryData<string, JpegScale> KindsAtEveryScale()
    {
        var data = new TheoryData<string, JpegScale>();
        string[] files =
        [
            "chelsea-cmyk.jpg", "chelsea-ycck.jpg", "chelsea-420-arithmetic.jpg", "chelsea-420-arithmetic-progressive.jpg",
            "chelsea-420-12bit.jpg", "chelsea-420-12bit-progressive.jpg", "chelsea-rgb.jpg",
        ];
        foreach (var file in files)
        {
            foreach (var scale in (JpegScale[])[JpegScale.Half, JpegScale.Quarter, JpegScale.Eighth])
                data.Add(file, scale);
        }

        return data;
    }

    private static void AgreesWithSkia(string file, double floor) => AgreesWithSkia(Read(file), floor, file);

    private static void AgreesWithSkia(byte[] bytes, double floor, string? file = null)
    {
        file ??= "the file";
        Assert.True(JpegDecoder.CanDecode(bytes), $"{file}: CanDecode says no.");
        var (expected, width, height) = SkiaOracle.DecodeRgba(bytes);

        using var decoded = JpegDecoder.Decode(bytes);

        Assert.Equal((width, height), (decoded.Width, decoded.Height));
        var psnr = Psnr(decoded.Pixels, expected);
        Assert.True(psnr > floor, $"{file}: PSNR against Skia's decode is {psnr:F1} dB.");
    }

    private static byte[] Read(string file) => File.ReadAllBytes(Path.Combine(Directory, file));

    // The segments before the first scan, each as its marker and its bytes, marker and length included.
    private static List<(byte Marker, byte[] Bytes)> Segments(byte[] jpeg, out int scan)
    {
        var segments = new List<(byte, byte[])>();
        var at = 2;
        while (jpeg[at + 1] != 0xDA)
        {
            var length = (jpeg[at + 2] << 8) | jpeg[at + 3];
            segments.Add((jpeg[at + 1], jpeg[at..(at + 2 + length)]));
            at += 2 + length;
        }

        scan = at;
        return segments;
    }

    private static byte[] Join(byte[] jpeg, IEnumerable<byte[]> segments, int scan) =>
        [.. jpeg[..2], .. segments.SelectMany(s => s), .. jpeg[scan..]];

    private static byte[] WithoutSegment(byte[] jpeg, byte marker)
    {
        var segments = Segments(jpeg, out var scan);
        Assert.Contains(segments, s => s.Marker == marker);
        return Join(jpeg, segments.Where(s => s.Marker != marker).Select(s => s.Bytes), scan);
    }

    // A JFIF APP0 first, as a JFIF file has it: version 1.01, no units, 1:1, no thumbnail.
    private static byte[] WithJfif(byte[] jpeg)
    {
        var segments = Segments(jpeg, out var scan);
        byte[] jfif = [0xFF, 0xE0, 0, 16, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0];
        return Join(jpeg, segments.Select(s => s.Bytes).Prepend(jfif), scan);
    }

    private static byte[] WithAdobeTransform(byte[] jpeg, byte transform)
    {
        var segments = Segments(jpeg, out var scan);
        var adobe = segments.Single(s => s.Marker == 0xEE).Bytes;
        Assert.Equal("Adobe", Encoding.ASCII.GetString(adobe, 4, 5));
        adobe[4 + 11] = transform;
        return Join(jpeg, segments.Select(s => s.Bytes), scan);
    }

    // A binary PPM of maxval 4095, big-endian 16-bit samples, as RGBA rounded to 8 bits.
    private static (byte[] Rgba, int Width, int Height) TwelveBitPpm(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var fields = new List<int>();
        var at = 2;
        while (fields.Count < 3)
        {
            while (char.IsWhiteSpace((char)bytes[at]))
                at++;
            var start = at;
            while (!char.IsWhiteSpace((char)bytes[at]))
                at++;
            fields.Add(int.Parse(Encoding.ASCII.GetString(bytes, start, at - start)));
        }

        at++;
        Assert.Equal("P6", Encoding.ASCII.GetString(bytes, 0, 2));
        Assert.Equal(4095, fields[2]);
        var (width, height) = (fields[0], fields[1]);
        var rgba = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            for (var c = 0; c < 3; c++)
            {
                var value = (bytes[at] << 8) | bytes[at + 1];
                at += 2;
                rgba[i * 4 + c] = (byte)((value * 255 + 2047) / 4095);
            }

            rgba[i * 4 + 3] = 255;
        }

        return (rgba, width, height);
    }

    private static double Psnr(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        Assert.Equal(a.Length, b.Length);
        double sum = 0;
        for (var i = 0; i < a.Length; i++)
        {
            double d = a[i] - b[i];
            sum += d * d;
        }

        var mse = sum / a.Length;
        return mse == 0 ? double.PositiveInfinity : 10 * Math.Log10(255.0 * 255.0 / mse);
    }
}
