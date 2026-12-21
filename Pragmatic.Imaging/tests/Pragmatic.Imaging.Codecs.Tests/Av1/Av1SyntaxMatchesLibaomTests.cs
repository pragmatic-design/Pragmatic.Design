using Pragmatic.Imaging.Codecs.Av1.Decoding;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Av1;

/// <summary>
///     The managed decoder reads each reference as libaom reads it: the same headers, and the same partitions, modes and
///     coefficients, line by line against the record libaom printed decoding the same bytes.
/// </summary>
public class Av1SyntaxMatchesLibaomTests
{
    public static TheoryData<string> References() => Av1References.All();

    [Theory]
    [MemberData(nameof(References))]
    public void The_headers_are_libaoms(string name)
    {
        var expected = Av1References.Syntax(name);
        var lines = new Av1SyntaxLines();

        Av1SyntaxDecoder.Decode(Av1References.Obus(name), lines);

        FirstDifference(lines.Lines.Take(2).ToList(), expected.Take(2).ToList()).Should().BeNull();
    }

    [Theory]
    [MemberData(nameof(References))]
    public void The_tiles_are_libaoms(string name)
    {
        var expected = Av1References.Syntax(name);
        var lines = new Av1SyntaxLines();

        Av1SyntaxDecoder.Decode(Av1References.Obus(name), lines);

        FirstDifference(lines.Lines, expected).Should().BeNull();
    }

    /// <summary>Where two records part, with the line of each: a whole record is too long to read in a failure.</summary>
    private static string? FirstDifference(IReadOnlyList<string> actual, IReadOnlyList<string> expected)
    {
        for (var i = 0; i < Math.Max(actual.Count, expected.Count); i++)
        {
            var mine = i < actual.Count ? actual[i] : "(none)";
            var libaoms = i < expected.Count ? expected[i] : "(none)";
            if (mine != libaoms)
                return $"line {i + 1}:\n  libaom:  {libaoms}\n  managed: {mine}";
        }

        return null;
    }
}
