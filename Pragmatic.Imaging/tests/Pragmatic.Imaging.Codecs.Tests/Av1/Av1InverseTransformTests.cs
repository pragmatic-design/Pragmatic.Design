using Pragmatic.Imaging.Codecs.Av1.Decoding;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Av1;

/// <summary>
///     The inverse transforms add to a prediction what libaom's C transforms add, which
///     <c>scripts/av1-references/gen-itx.c</c> printed as <c>libaom-inverse-transforms.txt.gz</c>: every transform size
///     with every type it allows, at 8, 10 and 12 bits, in three coefficient ranges, and the Walsh-Hadamard transform of
///     lossless blocks. Each line is <c>size type bd: coefficients; prediction; result</c>; the Walsh-Hadamard lines carry
///     type -1 and the end of block after the bit depth, 1 for libaom's DC-only shortcut, which the managed transform
///     matches without a branch of its own.
/// </summary>
public class Av1InverseTransformTests
{
    [Fact]
    public void Every_transform_adds_what_libaom_adds()
    {
        var lines = Av1References.ReadLines(Path.Combine(Av1References.Directory, "libaom-inverse-transforms.txt.gz"));
        var mismatches = new List<string>();
        var cases = new HashSet<(int Size, int Type, int BitDepth)>();

        foreach (var line in lines)
        {
            var colon = line.IndexOf(':');
            var head = line[..colon].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
            var parts = line[(colon + 1)..].Split(';');
            var coefficients = Numbers(parts[0]);
            var prediction = Numbers(parts[1]);
            var expected = Numbers(parts[2]);
            int txSize = head[0], txType = head[1], bitDepth = head[2];
            cases.Add((txSize, txType, bitDepth));

            var residual = new int[prediction.Length];
            if (txType < 0)
                Av1InverseTransform.InverseWalshHadamard(coefficients, residual);
            else
                Av1InverseTransform.Inverse(coefficients, txSize, txType, bitDepth, residual);

            var max = (1 << bitDepth) - 1;
            var actual = prediction.Select((p, i) => Math.Clamp(p + residual[i], 0, max)).ToArray();
            if (!actual.SequenceEqual(expected))
                mismatches.Add(line[..colon]);
        }

        // libaom's inter sets, which hold every intra type: 16 types at eight sizes, 12 at 16x16, DCT and identity at the
        // five sizes whose longer side is 32, DCT alone at the five with a 64 side. 155 pairs, at three bit depths, plus the
        // Walsh-Hadamard transform at three.
        cases.Count.Should().Be((8 * 16 + 12 + 5 * 2 + 5) * 3 + 3);
        lines.Length.Should().Be((8 * 16 + 12 + 5 * 2 + 5) * 3 * 3 + 3 * 2 * 3);
        mismatches.Should().BeEmpty();
    }

    private static int[] Numbers(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
}
