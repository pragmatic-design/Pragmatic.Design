using Pragmatic.Imaging.Codecs.Avif;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Av1;

/// <summary>
///     The managed AVIF decoder against libavif: each AVIF reference beside the AV1 ones, decoded by avifdec over dav1d
///     to <c>*.libavif.png</c> (provenance in the manifest), must come out of the managed decoder with the same red, green,
///     blue and alpha in every pixel. The tolerance is zero: the AV1 decode is bit-exact and the YUV to RGB conversion is
///     libavif's, operation for operation. Two references carry an alpha item, which avifdec writes as the PNG's alpha; the
///     others are opaque, and so must the managed decode be.
/// </summary>
public class AvifDecoderMatchesLibavifTests
{
    public static TheoryData<string> Files() => [.. Decoded()];

    [Fact]
    public void Every_avif_reference_has_libavifs_decode()
    {
        var avif = Directory.EnumerateFiles(Av1References.Directory, "*.avif").Select(p => Path.GetFileName(p)).Order(StringComparer.Ordinal);

        Decoded().Should().Equal(avif);
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void The_pixels_of_an_avif_file_are_libavifs(string name)
    {
        var file = File.ReadAllBytes(Path.Combine(Av1References.Directory, name));
        using var expected = PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Av1References.Directory, name + ".libavif.png")));
        using var managed = AvifDecoder.Decode(file);

        FirstDifference(managed, expected).Should().BeNull();
    }

    private static string[] Decoded() =>
    [
        .. Directory.EnumerateFiles(Av1References.Directory, "*.avif.libavif.png")
            .Select(p => Path.GetFileName(p)[..^".libavif.png".Length])
            .Order(StringComparer.Ordinal),
    ];

    private static string? FirstDifference(PixelBuffer managed, PixelBuffer expected)
    {
        if (managed.Width != expected.Width || managed.Height != expected.Height)
            return $"libavif's image is {expected.Width} x {expected.Height}, the managed one {managed.Width} x {managed.Height}";

        string? first = null;
        var differing = 0;
        var largest = 0;
        for (var y = 0; y < managed.Height; y++)
        {
            var ours = managed.Row(y);
            var theirs = expected.Row(y);
            for (var x = 0; x < managed.Width; x++)
            for (var channel = 0; channel < 4; channel++)
            {
                var difference = Math.Abs(ours[x * 4 + channel] - theirs[x * 4 + channel]);
                if (difference == 0)
                    continue;
                differing++;
                largest = Math.Max(largest, difference);
                first ??= $"channel {channel} at ({x}, {y}): libavif {theirs[x * 4 + channel]}, managed {ours[x * 4 + channel]}";
            }
        }

        return first is null ? null : $"{first}; {differing} samples differ, by up to {largest}";
    }
}
