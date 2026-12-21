using Pragmatic.Imaging.Codecs.Av1.Decoding;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Av1;

/// <summary>
///     The scans the decoder computes from their rule are libaom's tables, which <c>scripts/av1-references/gen-scans.c</c>
///     printed as <c>libaom-scans.txt.gz</c>: one line per transform size and type, <c>size type: positions</c>.
/// </summary>
public class Av1ScansTests
{
    [Fact]
    public void Every_scan_is_libaoms()
    {
        var lines = Av1References.ReadLines(Path.Combine(Av1References.Directory, "libaom-scans.txt.gz"));
        var mismatches = new List<string>();

        foreach (var line in lines)
        {
            var colon = line.IndexOf(':');
            var head = line[..colon].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int txSize = int.Parse(head[0]), txType = int.Parse(head[1]);
            var expected = line[(colon + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(short.Parse).ToArray();
            if (!Av1Scans.Of(txSize, txType).SequenceEqual(expected))
                mismatches.Add($"size {txSize} type {txType}");
        }

        lines.Length.Should().Be(19 * 16);
        mismatches.Should().BeEmpty();
    }
}
