using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Testing.Assertions;
using CoreQr = Pragmatic.Imaging.Codecs.Barcodes.QrCode;

namespace Pragmatic.Imaging.Tests.Parity;

/// <summary>
///     A QR code is no larger than the native library's: the qrcode crate picks the densest modes for the text at level
///     M, and the managed encoder, which replaced it, must not need more modules for the same text.
/// </summary>
public class TheQrCodeIsNoLargerThanTheNativeOneTests
{
    [NativeRequiredTheory]
    [InlineData("1234567890")]
    [InlineData("4006381333931")]
    [InlineData("ORDER-2026-000042")]
    [InlineData("HTTPS://PRAGMATICDESIGN.NET/ORDERS/42")]
    [InlineData("https://pragmaticdesign.net/orders?id=42")]
    [InlineData("https://example.com/i/333333333333333333333333333333333333333333333333333333333333")]
    [InlineData("Città, perché: UTF-8 bytes")]
    [InlineData("BCD\n002\n1\nSCT\nBPOTBEB1\nRed Cross of Belgium\nBE72000000001616\nEUR1\nCHAR\n\nUrgency fund\nSample EPC QR code")]
    [InlineData("The quick brown fox jumps over the lazy dog 1234567890 times, AND AGAIN IN CAPITALS: 0987654321.")]
    public void The_version_is_no_larger_than_the_native_library_s(string text)
    {
        // One pixel a module and no margin: the PNG's side is the symbol's, 17 + 4 x version.
        using var native = PngDecoder.Decode(NativeReference.QrPng(text));
        var nativeVersion = (native.Width - 17) / 4;

        var managed = CoreQr.Encode(text);

        managed.Version.Should().BeLessThanOrEqualTo(nativeVersion);
    }

    [NativeRequiredFact]
    public void Digits_past_what_byte_mode_holds_encode_as_the_native_library_encodes_them()
    {
        var digits = string.Concat(Enumerable.Range(0, 5596).Select(i => (char)('0' + i * 7 % 10)));
        using var native = PngDecoder.Decode(NativeReference.QrPng(digits));

        CoreQr.Encode(digits).Size.Should().Be(native.Width);
    }
}
