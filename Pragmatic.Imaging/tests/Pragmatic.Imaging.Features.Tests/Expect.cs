using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Features.Tests;

/// <summary>The oracles' comparisons: exact for a lossless path, SSIM for a lossy one.</summary>
public static class Expect
{
    /// <summary>The SSIM (luma) a lossy file at quality 90, or a resampling, keeps against its reference.</summary>
    public const double LossySsim = 0.95;

    public static void Same(RgbaImage actual, RgbaImage expected, string what)
    {
        SameSize(actual, expected, what);
        var a = actual.Pixels;
        var e = expected.Pixels;
        for (var i = 0; i < a.Length; i++)
        {
            if (a[i] == e[i])
                continue;
            var pixel = i / 4;
            throw new InvalidOperationException(
                $"{what}: pixel ({pixel % actual.Width}, {pixel / actual.Width}) channel {i % 4} is {a[i]}, not {e[i]}.");
        }
    }

    public static void Close(RgbaImage actual, RgbaImage expected, double minimumSsim, string what)
    {
        SameSize(actual, expected, what);
        var ssim = Ssim.Luma(actual, expected);
        if (ssim < minimumSsim)
            throw new InvalidOperationException($"{what}: SSIM {ssim:F4} against the reference, below {minimumSsim:F4}.");
    }

    public static void SameSize(RgbaImage actual, RgbaImage expected, string what)
    {
        if (actual.Width != expected.Width || actual.Height != expected.Height)
            throw new InvalidOperationException(
                $"{what}: {actual.Width} x {actual.Height}, not {expected.Width} x {expected.Height}.");
    }

    public static void That(bool condition, string what)
    {
        if (!condition)
            throw new InvalidOperationException(what);
    }
}
