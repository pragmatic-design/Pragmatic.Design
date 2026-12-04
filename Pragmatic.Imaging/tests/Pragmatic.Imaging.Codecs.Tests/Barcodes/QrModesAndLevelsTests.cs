using System.Text;
using Pragmatic.Imaging.Codecs.Barcodes;
using Xunit;
using ZXing;
using ZXing.Common;
using ZXing.QrCode.Internal;
using ZxingVersion = ZXing.QrCode.Internal.Version;

namespace Pragmatic.Imaging.Codecs.Tests.Barcodes;

/// <summary>
///     The QR encoder's modes and error correction levels, held to ZXing.Net: its tables, the version its compact encoder
///     (optimal segmentation) picks, and its reader.
/// </summary>
public class QrModesAndLevelsTests
{
    private static readonly QrErrorCorrection[] AllLevels = [QrErrorCorrection.L, QrErrorCorrection.M, QrErrorCorrection.Q, QrErrorCorrection.H];

    public static TheoryData<QrErrorCorrection> Levels => [.. AllLevels];

    private static ErrorCorrectionLevel Zxing(QrErrorCorrection level) => level switch
    {
        QrErrorCorrection.L => ErrorCorrectionLevel.L,
        QrErrorCorrection.M => ErrorCorrectionLevel.M,
        QrErrorCorrection.Q => ErrorCorrectionLevel.Q,
        _ => ErrorCorrectionLevel.H,
    };

    [Theory]
    [MemberData(nameof(Levels))]
    public void The_block_tables_are_the_standard_s_at_every_version(QrErrorCorrection level)
    {
        for (var version = 1; version <= 40; version++)
        {
            var expected = ZxingVersion.getVersionForNumber(version).getECBlocksForLevel(Zxing(level));
            var groups = expected.getECBlocks();
            var (ec, blocks1, data1, blocks2, data2) = QrTables.Blocks(version, level);

            Assert.Equal(expected.ECCodewordsPerBlock, ec);
            Assert.Equal((groups[0].Count, groups[0].DataCodewords), (blocks1, data1));
            Assert.Equal(groups.Length > 1 ? (groups[1].Count, groups[1].DataCodewords) : (0, 0), (blocks2, data2));
            Assert.Equal(QrTables.TotalCodewords(version), blocks1 * (data1 + ec) + blocks2 * (data2 + ec));
        }
    }

    [Fact]
    public void The_most_digits_a_symbol_holds_encode_at_version_40_and_read_back()
    {
        var random = new Random(1009);
        var digits = string.Concat(Enumerable.Range(0, 5596).Select(_ => (char)('0' + random.Next(10))));

        var qr = QrCode.Encode(digits);

        Assert.Equal(40, qr.Version);
        Assert.Equal(digits, Read(qr).Text);
        Assert.Throws<ArgumentException>(() => QrCode.Encode(digits + "1"));
    }

    public static TheoryData<string> Texts =>
    [
        "1234567890",
        "4006381333931",
        "ORDER-2026-000042",
        "HTTPS://PRAGMATICDESIGN.NET/ORDERS/42",
        "https://pragmaticdesign.net/orders?id=42",
        "https://example.com/i/" + new string('3', 60),
        "Città, perché: UTF-8 bytes",
        "BCD\n002\n1\nSCT\nBPOTBEB1\nRed Cross of Belgium\nBE72000000001616\nEUR1\nCHAR\n\nUrgency fund\nSample EPC QR code",
        "The quick brown fox jumps over the lazy dog 1234567890 times, AND AGAIN IN CAPITALS: 0987654321.",
    ];

    [Theory]
    [MemberData(nameof(Texts))]
    public void The_version_is_no_larger_than_an_optimally_segmented_encoder_s(string text)
    {
        var hints = new Dictionary<EncodeHintType, object>
        {
            [EncodeHintType.QR_COMPACT] = true,
            [EncodeHintType.CHARACTER_SET] = "UTF-8",
            [EncodeHintType.DISABLE_ECI] = true,
        };
        foreach (var level in AllLevels)
        {
            var expected = ZXing.QrCode.Internal.Encoder.encode(text, Zxing(level), hints).Version.VersionNumber;

            var qr = QrCode.Encode(text, level);

            Assert.True(qr.Version <= expected, $"{level}: version {qr.Version}, ZXing's compact encoder {expected}");
            Assert.Equal(text, Read(qr).Text);
        }
    }

    [Fact]
    public void A_text_of_mixed_kinds_is_split_into_the_modes_that_hold_it_smallest()
    {
        // 82 bytes in byte mode need version 5 at level M; the digits in numeric mode leave them in version 4.
        var qr = QrCode.Encode("https://example.com/i/" + new string('3', 60));

        Assert.Equal(4, qr.Version);
    }

    [Theory]
    [MemberData(nameof(Levels))]
    public void Every_level_reads_back_at_the_smallest_and_the_largest_version(QrErrorCorrection level)
    {
        var smallest = QrCode.Encode("A", level);
        // Byte mode at version 40: a four-bit mode, a sixteen-bit count, then the bytes.
        var most = (QrTables.DataCodewords(40, level) * 8 - 20) / 8;
        var text = new string('a', most);
        var largest = QrCode.Encode(text, level);

        Assert.Equal((1, level), (smallest.Version, smallest.ErrorCorrection));
        Assert.Equal((40, level), (largest.Version, largest.ErrorCorrection));
        foreach (var (qr, expected) in new[] { (smallest, "A"), (largest, text) })
        {
            var result = Read(qr);
            Assert.Equal(expected, result.Text);
            Assert.Equal(level.ToString(), result.ResultMetadata[ResultMetadataType.ERROR_CORRECTION_LEVEL]);
        }

        Assert.Throws<ArgumentException>(() => QrCode.Encode(text + "a", level));
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void The_bits_a_split_counts_are_the_bits_it_writes(string text)
    {
        var data = Encoding.UTF8.GetBytes(text);
        for (var versionClass = 0; versionClass < 3; versionClass++)
        {
            var (segments, bits) = QrSegments.Split(data, versionClass);
            var written = new QrBitBuffer(bits / 8 + 1);

            QrSegments.Write(written, data, segments, versionClass);

            Assert.Equal(bits, written.Length);
        }
    }

    [Fact]
    public void A_value_that_is_no_level_is_refused() =>
        Assert.Throws<ArgumentException>(() => QrCode.Encode("A", (QrErrorCorrection)4));

    [Fact]
    public void Bytes_are_split_into_modes_too() =>
        Assert.Equal(4, QrCode.Encode(Encoding.ASCII.GetBytes("https://example.com/i/" + new string('3', 60))).Version);

    private static Result Read(QrCode qr)
    {
        var image = BarcodeRaster.Qr(qr);
        var reader = new BarcodeReaderGeneric
        {
            Options = new DecodingOptions { PossibleFormats = [BarcodeFormat.QR_CODE], TryHarder = true, PureBarcode = false },
            AutoRotate = false,
        };
        var source = new RGBLuminanceSource(image.Rgba, image.Width, image.Height, RGBLuminanceSource.BitmapFormat.RGBA32);
        return reader.Decode(source) ?? throw new Xunit.Sdk.XunitException("ZXing read nothing.");
    }
}
