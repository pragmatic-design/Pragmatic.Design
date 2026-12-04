using System.Text.Json;
using Pragmatic.Imaging.Codecs.Animations;
using Pragmatic.Imaging.Codecs.Gif;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Tests.Formats;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Animations;

/// <summary>
///     The animated GIFs, WebPs and APNGs of <c>References/Animation</c>, with their provenance in its manifest: beside
///     each, <c>&lt;file&gt;.&lt;n&gt;.png</c> is frame n as the canvas shows it, and <c>&lt;file&gt;.timing.json</c> the
///     frame count, each delay in milliseconds and the loop count as Pillow reports it, the file's own field.
/// </summary>
internal static class AnimationFiles
{
    public static TheoryData<string> All() => FormatFiles.Of("Animation");

    /// <summary>
    ///     The frame count, the delays, and how many times the file is played: a GIF's loop field counts the repeats after
    ///     the first play, as browsers read it, and a GIF without one plays once; WebP's and APNG's count the plays.
    /// </summary>
    public static (int Frames, int[] Delays, int Plays) Timing(string name)
    {
        using var json = JsonDocument.Parse(FormatFiles.Read(name + ".timing.json"));
        var root = json.RootElement;
        var loop = root.GetProperty("loop");
        int? field = loop.ValueKind == JsonValueKind.Null ? null : loop.GetInt32();
        var plays = !name.EndsWith(".gif", StringComparison.Ordinal) ? field!.Value : field switch { null => 1, 0 => 0, var n => n.Value + 1 };
        return (root.GetProperty("frames").GetInt32(), [.. root.GetProperty("delays").EnumerateArray().Select(d => d.GetInt32())], plays);
    }

    public static Animation Decode(string name, byte[] file) => Path.GetExtension(name) switch
    {
        ".gif" => GifDecoder.DecodeAnimation(file),
        ".webp" => Codecs.WebP.WebPDecoder.DecodeAnimation(file),
        _ => PngDecoder.DecodeAnimation(file),
    };

    public static int FrameCount(string name, ReadOnlySpan<byte> file) => Path.GetExtension(name) switch
    {
        ".gif" => GifDecoder.FrameCount(file),
        ".webp" => Codecs.WebP.WebPDecoder.FrameCount(file),
        _ => PngDecoder.FrameCount(file),
    };

    public static byte[] Frame(string name, int n)
    {
        using var image = PngDecoder.Decode(FormatFiles.Read($"{name}.{n}.png"));
        image.Format.Should().Be(PixelFormat.Rgba8);
        return image.Pixels.ToArray();
    }

    /// <summary>
    ///     Whether two RGBA frames show the same thing: the same alpha everywhere, and the same colour wherever a pixel is
    ///     not fully transparent. What a transparent pixel's colour is depends on who wrote it, and shows nowhere.
    /// </summary>
    public static void AssertShows(ReadOnlySpan<byte> actual, ReadOnlySpan<byte> expected, string what)
    {
        actual.Length.Should().Be(expected.Length);
        for (var i = 0; i < expected.Length; i += 4)
        {
            if (actual[i + 3] != expected[i + 3] || expected[i + 3] != 0 && !actual.Slice(i, 3).SequenceEqual(expected.Slice(i, 3)))
                Assert.Fail($"{what}: pixel {i / 4} is {Hex(actual.Slice(i, 4))}, expected {Hex(expected.Slice(i, 4))}");
        }
    }

    public static void AssertSame(Animation actual, Animation expected, string what)
    {
        actual.Frames.Should().HaveCount(expected.Frames.Count);
        for (var n = 0; n < expected.Frames.Count; n++)
            AssertShows(actual.Frames[n].Image.Pixels, expected.Frames[n].Image.Pixels, $"{what}, frame {n}");
    }

    private static string Hex(ReadOnlySpan<byte> pixel) => Convert.ToHexString(pixel);
}
