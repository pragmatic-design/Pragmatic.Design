using System.Security.Cryptography;
using Pragmatic.Imaging.Codecs.Transforms;
using Xunit;

namespace Pragmatic.Imaging.Codecs.Tests.Transforms;

/// <summary>
///     The resampler's output, pinned by hash on synthetic images, recorded from the resampler as it stood before band processing (#988).
///     Not an oracle of what a resize should give (the resize is held to Pillow and SkiaSharp elsewhere): a record that a refactor of how
///     rows reach the arithmetic leaves every byte where it was. The cases take each path: kernel only, one and several 2×2 halvings, odd
///     sides, upscale, every filter, opaque and translucent, 8 and 16 bits. The opaque 8-bit ones are also fed a row at a time to
///     <see cref="StreamingResize" />, which must give the same hash.
/// </summary>
/// <remarks>
///     The six cases that halve an odd side were pinned again when its halving became a symmetric tent and the kernel placed the halved
///     image on the source (#1086), after a comparison with Pillow's resize of four photographs at three sizes gave an SSIM no lower on
///     any of them and higher on the two with odd sides. The three that halve nothing or only even sides kept their hashes.
/// </remarks>
public sealed class TheResizeArithmeticIsPinnedTests
{
    public static TheoryData<int, int, PixelFormat, bool, int, int, ResizeFilter, string> Cases() => new()
    {
        { 97, 61, PixelFormat.Rgba8, false, 60, 40, ResizeFilter.Lanczos3, "44D38BD687BB3E0B698F159AE4FE65604CF1221CEDEA621850AB11B29EC0E30F" },
        { 97, 61, PixelFormat.Rgba8, false, 40, 25, ResizeFilter.Lanczos3, "B8685C2E69671BB07034021F8320D83F1AD11DEF41E64670989D7E3BAE62BF6B" },
        { 333, 211, PixelFormat.Rgba8, false, 40, 25, ResizeFilter.Lanczos3, "9F652BD6293DC1FA3A1A57DC7C56536AD2C972263365A83884D4947BFC724589" },
        { 333, 211, PixelFormat.Rgba8, false, 41, 26, ResizeFilter.CatmullRom, "16C00B91559E93549C9B6DDAAB9F40218F296FFB9D0DB624C9C5312F90EDF48E" },
        { 333, 211, PixelFormat.Rgba8, false, 83, 52, ResizeFilter.Triangle, "BA78C7324081FEFEC2A8ED41ACAA2E7EE20E4DFC03155D6E8ED0F10CEC86F681" },
        { 256, 128, PixelFormat.Rgba8, false, 64, 32, ResizeFilter.Lanczos3, "C9F6B41EDC48EAA4179243E1563F8EF2213E6395E199D6CA5448B2EAD18A1EFA" },
        { 61, 97, PixelFormat.Rgba8, false, 130, 210, ResizeFilter.Lanczos3, "F9C646D19F54B53CC7368DB40076B640A700A5D335FDBF8592B5731A0144441C" },
        { 333, 211, PixelFormat.Rgba8, true, 40, 25, ResizeFilter.Lanczos3, "0FB2A8DB3FD8D8FD4AB73095933003CD6134149D5AFCC6B92A2F270677054D65" },
        { 333, 211, PixelFormat.Rgba16, false, 40, 25, ResizeFilter.Lanczos3, "835EBAB9025613521F6B1F03F66EB66220D92254876CB4E32BAD9E99950F313C" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void A_resize_gives_the_bytes_it_gave_before_band_processing(int width, int height, PixelFormat format, bool translucent,
        int targetWidth, int targetHeight, ResizeFilter filter, string expected)
    {
        using var source = Synthetic(width, height, format, translucent);

        using var resized = Resampler.Resize(source, targetWidth, targetHeight, filter);

        Assert.Equal(expected, Convert.ToHexString(SHA256.HashData(resized.Pixels)));
    }

    // The stream takes opaque 8-bit RGBA, a JPEG decode's rows; the other cases pin the whole-image path alone.
    public static TheoryData<int, int, PixelFormat, bool, int, int, ResizeFilter, string> StreamedCases()
    {
        var data = new TheoryData<int, int, PixelFormat, bool, int, int, ResizeFilter, string>();
        foreach (var values in Cases())
        {
            if ((PixelFormat)values[2]! == PixelFormat.Rgba8 && !(bool)values[3]!)
                data.Add((int)values[0]!, (int)values[1]!, PixelFormat.Rgba8, false, (int)values[4]!, (int)values[5]!, (ResizeFilter)values[6]!, (string)values[7]!);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(StreamedCases))]
    public void A_streamed_resize_gives_the_same_bytes(int width, int height, PixelFormat format, bool translucent,
        int targetWidth, int targetHeight, ResizeFilter filter, string expected)
    {
        using var source = Synthetic(width, height, format, translucent);

        using var stream = new StreamingResize(width, height, targetWidth, targetHeight, filter);
        for (var y = 0; y < height; y++)
            stream.Accept(source.Row(y).ToArray());
        using var resized = stream.Destination;

        Assert.Equal(expected, Convert.ToHexString(SHA256.HashData(resized.Pixels)));
    }

    /// <summary>A deterministic, busy image: a xorshift stream, so every pixel differs from its neighbours and no rounding hides behind a flat area.</summary>
    private static PixelBuffer Synthetic(int width, int height, PixelFormat format, bool translucent)
    {
        var image = new PixelBuffer(width, height, format);
        var state = 0x9E3779B9u;
        var bytes = image.Pixels;
        for (var i = 0; i < bytes.Length; i++)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            bytes[i] = (byte)state;
        }

        var bytesPerSample = format == PixelFormat.Rgba16 ? 2 : 1;
        if (!translucent)
        {
            for (var y = 0; y < height; y++)
            {
                var row = image.Row(y);
                for (var x = 0; x < width; x++)
                    row.Slice((x * 4 + 3) * bytesPerSample, bytesPerSample).Fill(0xFF);
            }
        }

        return image;
    }
}
