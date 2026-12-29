using Pragmatic.Imaging.Codecs.Jbig2;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Jbig2;

/// <summary>
///     The Huffman tables of T.88 Annex B: the codes B.3 assigns, read against the codes the annex prints for its tables,
///     the lower and upper ranges and the out-of-band value, and a table read from a table segment (7.4.13).
/// </summary>
public class Jbig2HuffmanTableTests
{
    // Table B.2 as T.88 prints it: 0 is "0", 1 "10", 2 "110", 3..10 "1110" and 3 bits, 11..74 "11110" and 6 bits, 75 and
    // up "111110" and 32 bits, OOB "111111".
    [Theory]
    [InlineData("0", 0)]
    [InlineData("10", 1)]
    [InlineData("110", 2)]
    [InlineData("1110" + "000", 3)]
    [InlineData("1110" + "111", 10)]
    [InlineData("11110" + "000000", 11)]
    [InlineData("11110" + "111111", 74)]
    [InlineData("111110" + "00000000000000000000000000000000", 75)]
    [InlineData("111110" + "00000000000000000000000000000101", 80)]
    public void Table_B2_reads_the_codes_the_annex_prints(string bits, int expected)
    {
        Jbig2StandardTables.Get(2).Decode(Reader(bits), "the value").Should().Be(expected);
    }

    [Fact]
    public void Table_B2_reads_its_out_of_band_code()
    {
        Jbig2StandardTables.Get(2).TryDecode(Reader("111111"), out _).Should().BeFalse();
    }

    // Table B.3: -256..-1 is "11111110" and 8 bits, the lower range "11111111" and 32 bits below -257, OOB "111110", 75 and
    // up "1111110".
    [Theory]
    [InlineData("11111110" + "00000000", -256)]
    [InlineData("11111110" + "11111111", -1)]
    [InlineData("11111111" + "00000000000000000000000000000000", -257)]
    [InlineData("11111111" + "00000000000000000000000000000011", -260)]
    [InlineData("1111110" + "00000000000000000000000000000001", 76)]
    [InlineData("0", 0)]
    public void Table_B3_reads_its_negative_and_lower_ranges(string bits, int expected)
    {
        Jbig2StandardTables.Get(3).Decode(Reader(bits), "the value").Should().Be(expected);
    }

    [Fact]
    public void Table_B3_reads_its_out_of_band_code()
    {
        Jbig2StandardTables.Get(3).TryDecode(Reader("111110"), out _).Should().BeFalse();
    }

    [Fact]
    public void Every_standard_table_builds()
    {
        for (var number = 1; number <= 15; number++)
            Jbig2StandardTables.Get(number).Should().NotBeNull();
    }

    [Fact]
    public void A_table_segment_codes_its_lines_its_ranges_and_out_of_band()
    {
        // HTOOB set, HTPS 3 bits, HTRS 2 bits; HTLOW 10, HTHIGH 18. Lines: [10, 14) with a prefix of length 1 and 2 range
        // bits, [14, 18) with length 2 and 2 range bits; then the lower range with length 3, the upper with 4, OOB with 4.
        // B.3 gives them "0", "10", "110", "1110" and "1111". The lower range counts down from HTLOW - 1 = 9.
        var segment = Segment(flags: 0b0_001_010_1, low: 10, high: 18,
            "001" + "10" + "010" + "10" + "011" + "100" + "100");
        var table = Jbig2HuffmanTable.Read(segment);

        table.Decode(Reader("0" + "11"), "line 1").Should().Be(13);
        table.Decode(Reader("10" + "00"), "line 2").Should().Be(14);
        table.Decode(Reader("110" + "00000000000000000000000000000010"), "the lower range").Should().Be(7);
        table.Decode(Reader("1110" + "00000000000000000000000000000100"), "the upper range").Should().Be(22);
        table.TryDecode(Reader("1111"), out _).Should().BeFalse();
    }

    [Fact]
    public void A_table_with_more_codes_than_its_lengths_hold_is_refused()
    {
        var build = () => new Jbig2HuffmanTable([new(1, 0, 0), new(1, 0, 1), new(1, 0, 2)]);

        build.Should().Throw<ImageDecodeException>().WithMessage("*more codes*");
    }

    [Fact]
    public void Data_that_ends_in_a_code_is_refused()
    {
        // A byte that holds the upper range's prefix and two of its 32 bits.
        var read = () => Jbig2StandardTables.Get(2).Decode(Reader("11111001"), "the value");

        read.Should().Throw<ImageDecodeException>().WithMessage("*ends in the middle*");
    }

    private static Jbig2BitReader Reader(string bits) => new(Pack(bits));

    private static byte[] Segment(int flags, int low, int high, string lineBits)
    {
        byte[] header = [(byte)flags, .. BigEndian(low), .. BigEndian(high)];
        return [.. header, .. Pack(lineBits)];
    }

    private static byte[] BigEndian(int value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    private static byte[] Pack(string bits)
    {
        var bytes = new byte[(bits.Length + 7) / 8];
        for (var i = 0; i < bits.Length; i++)
        {
            if (bits[i] == '1')
                bytes[i / 8] |= (byte)(0x80 >> (i % 8));
        }

        return bytes;
    }
}
