using System.Globalization;
using System.Text;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Drawing;

/// <summary>
///     Before anything is timed, every scene is drawn by both libraries and the run fails unless the two agree, so the
///     benchmark compares the same picture: to the SSIM #987 states (0.98, on luma), and to a mean difference of 1.5 steps,
///     as the text tests hold text. It writes each scene's SSIM and mean difference to the report.
/// </summary>
/// <remarks>
///     The SSIM alone lets a wrong picture through: filling the even-odd ring's hole kept the shapes at 0.9807, since the hole
///     is flat in both pictures and only its edge differs. The mean difference was 4.44 there.
/// </remarks>
public static class DrawingVerification
{
    public const double MinSsim = 0.98;

    public const double MaxMeanDifference = 1.5;

    public static IReadOnlyList<string> Libraries { get; } = ["Pragmatic.Imaging", "SkiaSharp"];

    /// <summary>Checks every scene, and returns the report of agreement as markdown.</summary>
    public static string Run()
    {
        using var scenes = new SceneSet();
        using var ours = Create(Libraries[0], scenes);
        using var skia = Create(Libraries[1], scenes);
        var report = new StringBuilder();
        report.AppendLine("| Scene | SSIM (luma) against SkiaSharp | Mean difference (steps of 255) |");
        report.AppendLine("|---|---|---|");

        foreach (var scene in Enum.GetValues<DrawingScene>())
        {
            ours.Draw(scene);
            skia.Draw(scene);
            var (actual, expected) = (ours.Snapshot(), skia.Snapshot());
            var ssim = Ssim.Luma(actual, expected);
            if (!(ssim >= MinSsim))
                throw new InvalidOperationException($"Verification failed: the scene {scene} is at an SSIM of {ssim:F4} from SkiaSharp's, below {MinSsim}.");
            var difference = MeanDifference(actual, expected);
            if (!(difference <= MaxMeanDifference))
                throw new InvalidOperationException($"Verification failed: the scene {scene} differs from SkiaSharp's by {difference:F2} steps on average, above {MaxMeanDifference}.");
            if (Blank(actual))
                throw new InvalidOperationException($"Verification failed: the scene {scene} drew nothing.");

            report.AppendLine(string.Create(CultureInfo.InvariantCulture, $"| {scene} | {ssim:F4} | {difference:F2} |"));
        }

        return report.ToString();
    }

    internal static IDrawingCanvas Create(string library, SceneSet scenes) => library switch
    {
        "Pragmatic.Imaging" => new PragmaticCanvas(scenes),
        "SkiaSharp" => new SkiaCanvas(scenes),
        _ => throw new ArgumentOutOfRangeException(nameof(library), library, "No such library."),
    };

    // Two blank canvases agree perfectly: a scene that draws nothing in both would pass the SSIM.
    private static bool Blank(RgbaImage image) => image.Pixels.AsSpan().IndexOfAnyExcept((byte)255) < 0;

    private static double MeanDifference(RgbaImage actual, RgbaImage expected)
    {
        var total = 0L;
        for (var i = 0; i < actual.Pixels.Length; i++)
            total += Math.Abs(actual.Pixels[i] - expected.Pixels[i]);
        return (double)total / actual.Pixels.Length;
    }
}
