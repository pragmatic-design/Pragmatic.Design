using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Tests.Reading;

/// <summary>
///     Every filter that expands its input stops at <see cref="PdfReadLimits.MaxDecodedLength" />, with the limit named, and
///     decodes in full within it. Flate is proved through a whole file, in <c>HostileFileTests</c>.
/// </summary>
public class FilterLimitTests
{
    private const int Limit = 1000;

    private static PdfReadBudget Budget() => new(new PdfReadLimits { MaxDecodedLength = Limit });

    private static void StopsAtTheLimit(string filter, byte[] encoded, int decodedLength)
    {
        var failure = Assert.Throws<PdfLimitException>(() => PdfFilters.Decode(encoded, [filter], [], out _, Budget()));
        Assert.Equal(PdfReadLimit.DecodedLength, failure.Limit);

        var within = new PdfReadBudget(new PdfReadLimits { MaxDecodedLength = decodedLength });
        Assert.Equal(decodedLength, PdfFilters.Decode(encoded, [filter], [], out _, within).Length);
    }

    [Fact]
    public void RunLength_stops_at_the_limit()
    {
        // 2 bytes for every 128: a run of 128 nines, 20 times.
        var encoded = Enumerable.Repeat<byte[]>([129, 9], 20).SelectMany(run => run).Append((byte)128).ToArray();
        StopsAtTheLimit("RunLengthDecode", encoded, 20 * 128);
    }

    [Fact]
    public void Ascii85_stops_at_the_limit()
    {
        // 'z' is four zero bytes.
        var encoded = Enumerable.Repeat((byte)'z', 400).Concat("~>"u8.ToArray()).ToArray();
        StopsAtTheLimit("ASCII85Decode", encoded, 1600);
    }

    [Fact]
    public void Lzw_stops_at_the_limit()
    {
        // The code for byte 0 then a clear, 2,000 times: one byte out per 18 bits in, the code width never growing.
        var bits = new List<bool>();
        for (var i = 0; i < 2000; i++)
        {
            Code(bits, 0);
            Code(bits, 256);
        }

        Code(bits, 257);
        var encoded = new byte[(bits.Count + 7) / 8];
        for (var i = 0; i < bits.Count; i++)
        {
            if (bits[i])
                encoded[i / 8] |= (byte)(0x80 >> (i % 8));
        }

        StopsAtTheLimit("LZWDecode", encoded, 2000);

        static void Code(List<bool> bits, int code)
        {
            for (var b = 8; b >= 0; b--)
                bits.Add(((code >> b) & 1) == 1);
        }
    }

    [Fact]
    public void Without_a_budget_the_filters_decode_as_before()
    {
        byte[] encoded = [129, 9, 128];
        Assert.Equal(128, PdfFilters.Decode(encoded, ["RunLengthDecode"], new List<PdfDictionary?>(), out _).Length);
    }
}
