using System.Globalization;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Jpeg2000;

namespace Pragmatic.Imaging.Benchmarks;

/// <summary>
///     The JPEG 2000 conformance check of ITU-T T.803, class 1: each codestream of profiles 0 and 1 decoded by the managed
///     decoder and compared, component by component, with the reference decode in PGX, within the peak error and mean
///     squared error the class allows. The files are not in the repository (their licence does not say they may be
///     redistributed): <c>scripts/jpeg2000-conformance/fetch.mjs</c> downloads them from openjpeg-data, at a pinned commit,
///     into the folder this reads.
/// </summary>
/// <remarks>
///     The tolerances are OpenJPEG 2.5.4's (<c>tests/conformance/CMakeLists.txt</c>), copied here as written there, one
///     entry per file, components apart by colons. p0_08 is compared at a resolution reduced by one level, which the
///     decoder does not offer: it is reported, not checked.
/// </remarks>
internal static class Jpeg2000Conformance
{
    private const string Profile0Components = "1;1;1;3;4;4;3;3;1;3;1;1;4;3;1;1";
    private const string Profile0Reduction = "0;0;0;0;0;0;0;1;0;0;0;0;0;0;0;0";
    private const string Profile0Peak = "0;0;0;5:4:6;2:2:2:0;635:403:378:0;0:0:0;0:0:0;0;0:0:0;0;0;0:0:0:0;0:0:0;0;0";
    private const string Profile0Mse = "0;0;0;0.776:0.626:1.070;0.302:0.307:0.269:0;11287:6124:3968:0;0:0:0;0:0:0;0;0:0:0;0;0;0:0:0:0;0:0:0;0;0";
    private const string Profile1Components = "1;3;4;1;3;3;2";
    private const string Profile1Peak = "0;5:4:6;2:2:1:0;624;40:40:40;2:2:2;0:0";
    private const string Profile1Mse = "0;0.765:0.616:1.051;0.3:0.210:0.200:0;3080;8.458:9.816:10.154;0.6:0.6:0.6;0:0";

    /// <summary>Checks every file, prints a line for each, and returns how many failed.</summary>
    public static int Run(string folder)
    {
        var failed = 0;
        failed += RunProfile(folder, 0, Profile0Components, Profile0Reduction, Profile0Peak, Profile0Mse);
        failed += RunProfile(folder, 1, Profile1Components, null, Profile1Peak, Profile1Mse);
        Console.WriteLine(failed == 0 ? "✅ Every checked codestream is within the T.803 class 1 tolerances." : $"❌ {failed} codestream(s) outside the tolerances.");
        return failed;
    }

    private static int RunProfile(string folder, int profile, string components, string? reduction, string peak, string mse)
    {
        var counts = components.Split(';');
        var reductions = reduction?.Split(';');
        var peaks = peak.Split(';');
        var errors = mse.Split(';');
        var failed = 0;
        for (var i = 0; i < counts.Length; i++)
        {
            var name = $"p{profile}_{i + 1:00}";
            if (reductions is not null && reductions[i] != "0")
            {
                Console.WriteLine($"{name}: not checked, its reference is decoded {reductions[i]} resolution level(s) down.");
                continue;
            }

            var result = Check(folder, name, $"c1p{profile}_{i + 1:00}", int.Parse(counts[i], CultureInfo.InvariantCulture),
                Limits(peaks[i]), Limits(errors[i]));
            Console.WriteLine($"{name}: {result.Message}");
            if (!result.Passed)
                failed++;
        }

        return failed;
    }

    private static (bool Passed, string Message) Check(string folder, string name, string reference, int count, double[] peaks, double[] errors)
    {
        Jpeg2000Image image;
        try
        {
            image = Jpeg2000Decoder.Decode(File.ReadAllBytes(Path.Combine(folder, name + ".j2k")));
        }
        catch (ImageDecodeException refused)
        {
            return (false, $"refused: {refused.Message}");
        }

        using (image)
        {
            // p0_13 codes 257 components and the reference decodes the first four, as OpenJPEG's compare does (-n).
            if (image.Components.Count < count)
                return (false, $"{image.Components.Count} component(s), the reference has {count}.");
            var report = new List<string>();
            var passed = true;
            for (var c = 0; c < count; c++)
            {
                var expected = Pgx.Read(Path.Combine(folder, $"{reference}_{c}.pgx"));
                var actual = image.Components[c];
                if (actual.Width != expected.Width || actual.Height != expected.Height)
                    return (false, $"component {c} is {actual.Width} x {actual.Height}, the reference {expected.Width} x {expected.Height}.");
                var (worst, meanSquare) = Compare(actual.Samples, expected.Samples);
                var within = worst <= peaks[c] && meanSquare <= errors[c];
                passed &= within;
                report.Add(string.Create(CultureInfo.InvariantCulture,
                    $"c{c} peak {worst} (≤ {peaks[c]}) mse {meanSquare:0.###} (≤ {errors[c]}){(within ? "" : " ✗")}"));
            }

            return (passed, (passed ? "pass, " : "FAIL, ") + string.Join("; ", report));
        }
    }

    private static (int Worst, double MeanSquare) Compare(ReadOnlySpan<int> actual, ReadOnlySpan<int> expected)
    {
        var worst = 0;
        var sum = 0.0;
        for (var i = 0; i < expected.Length; i++)
        {
            var difference = actual[i] - expected[i];
            worst = Math.Max(worst, Math.Abs(difference));
            sum += (double)difference * difference;
        }

        return (worst, expected.Length == 0 ? 0 : sum / expected.Length);
    }

    private static double[] Limits(string entry) =>
        [.. entry.Split(':').Select(limit => double.Parse(limit, CultureInfo.InvariantCulture))];
}
