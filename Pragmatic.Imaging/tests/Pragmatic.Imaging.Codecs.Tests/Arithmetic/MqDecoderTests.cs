using Pragmatic.Imaging.Codecs.Arithmetic;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Arithmetic;

public sealed class MqDecoderTests
{
    // ITU-T T.88 (JBIG2), Annex H.2, "Test sequence for arithmetic coder": these 30 coded bytes are the 32 data bytes below,
    // coded bit by bit, most significant first, in a single context starting at state 0 with MPS 0. The sequence walks the
    // state table through both kinds of exchange and the bit stuffing after 0xFF.
    private static readonly byte[] Coded =
    [
        0x84, 0xC7, 0x3B, 0xFC, 0xE1, 0xA1, 0x43, 0x04, 0x02, 0x20, 0x00, 0x00, 0x41, 0x0D, 0xBB, 0x86,
        0xF4, 0x31, 0x7F, 0xFF, 0x88, 0xFF, 0x37, 0x47, 0x1A, 0xDB, 0x6A, 0xDF, 0xFF, 0xAC,
    ];

    private static readonly byte[] Data =
    [
        0x00, 0x02, 0x00, 0x51, 0x00, 0x00, 0x00, 0xC0, 0x03, 0x52, 0x87, 0x2A, 0xAA, 0xAA, 0xAA, 0xAA,
        0x82, 0xC0, 0x20, 0x00, 0xFC, 0xD7, 0x9E, 0xF6, 0xBF, 0x7F, 0xED, 0x90, 0x4F, 0x46, 0xA3, 0xBF,
    ];

    [Fact]
    public void Decode_OfTheT88TestSequence_GivesItsData()
    {
        var decoder = new MqDecoder(Coded);
        byte context = 0;
        var decoded = new byte[Data.Length];

        for (var i = 0; i < decoded.Length * 8; i++)
            decoded[i / 8] |= (byte)(decoder.Decode(ref context) << (7 - i % 8));

        decoded.Should().Equal(Data);
    }

    [Fact]
    public void Decode_AtAMarker_ReadsNothingPastIt()
    {
        // 0xFF then a byte above 0x8F is a marker: the segment ends there, so whatever follows decodes as the end does.
        byte[] withMarker = [.. Coded[..9], 0xFF, 0x90, 0x12, 0x34, 0x56];
        byte[] ended = [.. Coded[..9], 0xFF];

        Symbols(withMarker, 400).Should().Equal(Symbols(ended, 400));
        Symbols([.. Coded[..9], 0xFF, 0x7F, 0x12, 0x34, 0x56], 400).Should().NotEqual(Symbols(ended, 400));
    }

    private static int[] Symbols(byte[] data, int count)
    {
        var decoder = new MqDecoder(data);
        byte context = 0;
        var symbols = new int[count];
        for (var i = 0; i < count; i++)
            symbols[i] = decoder.Decode(ref context);
        return symbols;
    }

    [Fact]
    public void Decode_PastTheEndOfTheData_KeepsAnsweringWithoutReadingFurther()
    {
        // Past the end the decoder is fed 0xFF00 as T.88 specifies at a marker: every call returns, and none reads outside.
        var decoder = new MqDecoder(ReadOnlyMemory<byte>.Empty);
        Span<byte> contexts = stackalloc byte[4];

        for (var i = 0; i < 1_000_000; i++)
            decoder.Decode(ref contexts[i & 3]).Should().BeInRange(0, 1);
    }

    [Fact]
    public void Decode_OfAContextAtTheLastState_StaysWithinTheTable()
    {
        // State 46 is the uniform context JPEG 2000 uses: both of its successors are itself.
        var decoder = new MqDecoder(Coded);
        byte context = 46 << 1;

        for (var i = 0; i < 10_000; i++)
            decoder.Decode(ref context);

        (context >> 1).Should().Be(46);
    }
}
