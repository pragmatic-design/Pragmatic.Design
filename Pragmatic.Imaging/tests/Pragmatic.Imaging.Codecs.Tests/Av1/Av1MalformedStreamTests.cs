using Pragmatic.Imaging.Codecs.Av1.Decoding;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Av1;

/// <summary>
///     A truncated or damaged stream is refused with <see cref="ImageDecodeException" />, or read as whatever it now says;
///     it never escapes as an index, overflow or null reference fault.
/// </summary>
public class Av1MalformedStreamTests
{
    public static TheoryData<string> References() => Av1References.All();

    [Theory]
    [MemberData(nameof(References))]
    public void A_truncated_stream_is_refused_as_malformed(string name)
    {
        var obus = Av1References.Obus(name);
        var faults = new List<string>();

        for (var cut = 1; cut < 64; cut++)
        {
            var length = obus.Length * cut / 64;
            if (!Refuses(obus.AsSpan(0, length).ToArray()))
                faults.Add($"cut at {length} of {obus.Length}: {Thrown(obus.AsSpan(0, length).ToArray())?.GetType().Name ?? "read"}");
        }

        faults.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(References))]
    public void A_damaged_stream_is_refused_or_read(string name)
    {
        var obus = Av1References.Obus(name);
        var faults = new List<string>();
        var random = new Random(1040);

        for (var trial = 0; trial < 200; trial++)
        {
            var damaged = obus.ToArray();
            var at = random.Next(damaged.Length);
            damaged[at] ^= (byte)(1 << random.Next(8));
            Probe(damaged, $"bit flipped at byte {at}", faults);
        }

        faults.Should().BeEmpty();
    }

    [Fact]
    public void Trailing_garbage_after_the_symbols_is_refused()
    {
        var obus = Av1References.Obus("coffee-420.obu");
        var damaged = obus.ToArray();
        var tile = Av1ObuReader.Read(obus).Tiles[0];
        // The last byte of the tile ends in the padding after the symbols, which must be zero.
        damaged[tile.End.GetOffset(obus.Length) - 1] ^= 0x01;

        var refused = Refuses(damaged);

        refused.Should().BeTrue();
    }

    private static void Probe(byte[] stream, string what, List<string> faults)
    {
        var thrown = Thrown(stream);
        if (thrown is not null and not ImageDecodeException)
            faults.Add($"{what}: {thrown.GetType().Name}: {thrown.Message}");
    }

    private static bool Refuses(byte[] stream) => Thrown(stream) is ImageDecodeException;

    private static Exception? Thrown(byte[] stream)
    {
        try
        {
            Av1SyntaxDecoder.Decode(stream, new Av1SyntaxLines());
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }
}
