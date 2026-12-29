using Pragmatic.Imaging.Codecs.Arithmetic;
using Pragmatic.Imaging.Codecs.Jbig2;
using Pragmatic.Imaging.Codecs.Tests.Arithmetic;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Jbig2;

/// <summary>
///     The integer and symbol identifier decoders of T.88 Annex A, read back from an encoder written from the same annex:
///     every range of Table A.1 at both of its ends, negatives, the out-of-band value, and several decoders interleaved
///     on one coder, as a text region uses them.
/// </summary>
public class Jbig2IntegerDecoderTests
{
    private static readonly int?[] Values =
        [0, 1, 3, 4, 19, 20, 83, 84, 339, 340, 4435, 4436, 70000, int.MaxValue, -1, -3, -4, -4436, -70000, null, 2, null];

    [Fact]
    public void Every_range_of_table_A1_reads_back()
    {
        var encoder = new MqEncoder();
        var write = new Jbig2IntegerEncoder();
        foreach (var value in Values)
            write.Encode(encoder, value);
        var coder = new MqDecoder(encoder.Finish());

        var read = new Jbig2IntegerDecoder();
        var decoded = Values.Select(_ => read.TryDecode(coder, out var value) ? value : (int?)null).ToArray();

        decoded.Should().Equal(Values);
    }

    [Fact]
    public void Decoders_sharing_a_coder_keep_their_own_contexts()
    {
        // Two decoders whose values differ in kind: if they shared contexts, each would be read with the other's statistics
        // and drift, which a long interleaved run shows.
        var encoder = new MqEncoder();
        var (writeSmall, writeLarge) = (new Jbig2IntegerEncoder(), new Jbig2IntegerEncoder());
        for (var i = 0; i < 300; i++)
        {
            writeSmall.Encode(encoder, i % 3);
            writeLarge.Encode(encoder, 5000 + i * 37);
        }

        var coder = new MqDecoder(encoder.Finish());
        var (small, large) = (new Jbig2IntegerDecoder(), new Jbig2IntegerDecoder());
        for (var i = 0; i < 300; i++)
        {
            small.Decode(coder, "a small value").Should().Be(i % 3);
            large.Decode(coder, "a large value").Should().Be(5000 + i * 37);
        }
    }

    [Fact]
    public void An_out_of_band_value_where_one_is_not_allowed_is_refused()
    {
        var encoder = new MqEncoder();
        new Jbig2IntegerEncoder().Encode(encoder, null);
        var coder = new MqDecoder(encoder.Finish());

        var refuse = () => new Jbig2IntegerDecoder().Decode(coder, "a symbol's height");

        refuse.Should().Throw<ImageDecodeException>().WithMessage("*height is out of band*");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(12)]
    public void Symbol_identifiers_of_any_code_length_read_back(int codeLength)
    {
        var ids = Enumerable.Range(0, 200).Select(i => (int)((i * 2654435761u) % (1u << codeLength))).ToArray();
        var encoder = new MqEncoder();
        var contexts = new byte[1 << (codeLength + 1)];
        foreach (var id in ids)
        {
            // A.3, the encoding side: the bits of the identifier, most significant first, each in the context of those before.
            var prev = 1;
            for (var i = codeLength - 1; i >= 0; i--)
            {
                var bit = (id >> i) & 1;
                encoder.Encode(ref contexts[prev], bit);
                prev = (prev << 1) | bit;
            }
        }

        var coder = new MqDecoder(encoder.Finish());
        var read = new Jbig2SymbolIdDecoder(codeLength);

        ids.Select(_ => read.Decode(coder)).Should().Equal(ids);
    }
}
