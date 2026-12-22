using Pragmatic.Imaging.Codecs.Av1.Decoding;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Av1;

/// <summary>
///     Every way AV1 predicts an intra frame's block is reconstructed bit-exact by at least one 8-bit reference of
///     <see cref="Av1ReconstructionMatchesLibaomTests" />: the table names one for each.
/// </summary>
public class Av1PredictionCoverageTests
{
    private static readonly Dictionary<string, string> ExercisedBy = new()
    {
        ["Y DC"] = "astronaut-444.obu",
        ["Y V"] = "astronaut-444.obu",
        ["Y H"] = "astronaut-444.obu",
        ["Y D45"] = "astronaut-444.obu",
        ["Y D135"] = "astronaut-444.obu",
        ["Y D113"] = "astronaut-444.obu",
        ["Y D157"] = "astronaut-444.obu",
        ["Y D203"] = "astronaut-444.obu",
        ["Y D67"] = "astronaut-444.obu",
        ["Y SMOOTH"] = "astronaut-444.obu",
        ["Y SMOOTH_V"] = "chelsea-420-full-header.obu",
        ["Y SMOOTH_H"] = "chelsea-420-full-header.obu",
        ["Y PAETH"] = "astronaut-444.obu",
        ["UV DC"] = "astronaut-444.obu",
        ["UV V"] = "astronaut-444.obu",
        ["UV H"] = "astronaut-444.obu",
        ["UV D45"] = "astronaut-444.obu",
        ["UV D135"] = "astronaut-444.obu",
        ["UV D113"] = "astronaut-444.obu",
        ["UV D157"] = "astronaut-444.obu",
        ["UV D203"] = "astronaut-grain.obu",
        ["UV D67"] = "astronaut-444.obu",
        ["UV SMOOTH"] = "astronaut-444.obu",
        ["UV SMOOTH_V"] = "chelsea-420-full-header.obu",
        ["UV SMOOTH_H"] = "chelsea-420-full-header.obu",
        ["UV PAETH"] = "astronaut-444.obu",
        ["UV CFL"] = "astronaut-444.obu",
        ["filter intra 0"] = "chelsea-420-full-header.obu",
        ["filter intra 1"] = "chelsea-420-full-header.obu",
        ["filter intra 2"] = "chelsea-420-full-header.obu",
        ["filter intra 3"] = "chelsea-420-full-header.obu",
        ["filter intra 4"] = "chelsea-420-full-header.obu",
        ["palette Y"] = "rocket-sky-tx64.obu",
        ["palette UV"] = "rocket-sky-tx64.obu",
        ["intrabc"] = "rocket-sky-tx64.obu",
        ["intrabc chroma between two samples"] = "screen-420-intrabc.obu",
        ["intrabc chroma between four samples"] = "screen-420-intrabc.obu",
        ["angle delta Y"] = "astronaut-444.obu",
        ["angle delta UV"] = "astronaut-444.obu",
        ["lossless"] = "coffee-lossless.obu",
    };

    [Fact]
    public void Every_prediction_mode_is_in_a_reference()
    {
        var used = new Dictionary<string, HashSet<string>>();
        foreach (string name in Av1ReconstructionMatchesLibaomTests.References())
        {
            var modes = new Av1PredictionModes();
            Av1SyntaxDecoder.Decode(Av1References.Obus(name), modes);
            used[name] = modes.Seen;
        }

        var missing = new List<string>();
        foreach (var (mode, reference) in ExercisedBy)
        {
            if (!used.TryGetValue(reference, out var seen) || !seen.Contains(mode))
                missing.Add($"{mode} is not in {reference}");
        }

        var all = used.Values.SelectMany(s => s).Distinct().Order(StringComparer.Ordinal).ToList();
        var unlisted = all.Where(mode => !ExercisedBy.ContainsKey(mode))
            .Select(mode => $"{mode}: {string.Join(", ", used.Where(u => u.Value.Contains(mode)).Select(u => u.Key))}");

        missing.Should().BeEmpty();
        string.Join(Environment.NewLine, unlisted).Should().BeEmpty();
        ExercisedBy.Keys.Should().BeEquivalentTo(Expected);
    }

    /// <summary>
    ///     The 13 luma modes, the 14 chroma modes with CFL, the five filter intra modes, palette both ways, intra block copy
    ///     whole and between chroma samples, angle deltas, lossless.
    /// </summary>
    private static readonly string[] Expected =
    [
        "Y DC", "Y V", "Y H", "Y D45", "Y D135", "Y D113", "Y D157", "Y D203", "Y D67", "Y SMOOTH", "Y SMOOTH_V", "Y SMOOTH_H", "Y PAETH",
        "UV DC", "UV V", "UV H", "UV D45", "UV D135", "UV D113", "UV D157", "UV D203", "UV D67", "UV SMOOTH", "UV SMOOTH_V",
        "UV SMOOTH_H", "UV PAETH", "UV CFL",
        "filter intra 0", "filter intra 1", "filter intra 2", "filter intra 3", "filter intra 4",
        "palette Y", "palette UV", "intrabc", "intrabc chroma between two samples", "intrabc chroma between four samples",
        "angle delta Y", "angle delta UV", "lossless",
    ];
}
