using Pragmatic.Imaging.Codecs.WebP;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests.Parity;

/// <summary>
///     The managed WebP decoder against the native one it replaces, on every file libwebp wrote for the
///     codec tests (where the managed decoder is also held to libwebp's own pixels, exactly).
/// </summary>
public sealed class TheWebPDecoderMatchesTheNativeOneTests
{
    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "References", "WebP");

    [Fact]
    public void Decode_OfEveryFile_MatchesTheNativeDecoder()
    {
        var failures = new List<string>();
        foreach (var path in Directory.EnumerateFiles(Files, "*.webp").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(path);
            var encoded = File.ReadAllBytes(path);
            using var managed = WebPDecoder.Decode(encoded);
            var native = NativeReference.Decode(encoded);
            if (managed.Width != native.Width || managed.Height != native.Height)
                failures.Add($"{name}: {managed.Width} x {managed.Height}, native {native.Width} x {native.Height}");
            else if (NativeReference.Digest(managed.Pixels) != native.Sha256)
                failures.Add($"{name}: the pixels differ");
        }

        failures.Should().BeEmpty(string.Join(Environment.NewLine, failures));
    }
}
