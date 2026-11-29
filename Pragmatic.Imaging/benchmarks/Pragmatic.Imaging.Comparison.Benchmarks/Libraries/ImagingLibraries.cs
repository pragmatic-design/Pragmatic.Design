namespace Pragmatic.Imaging.Comparison.Benchmarks.Libraries;

/// <summary>The libraries compared, by the name the benchmark rows and the report use.</summary>
/// <remarks>
///     ImageSharp is not among them, by the owner's decision of 2026-11-28: 3.2 and later fail the build without a Six
///     Labors licence key, and 3.1.12, the last without that check, carries six security advisories fixed only from 3.2.
/// </remarks>
public static class ImagingLibraries
{
    public static readonly string[] Names = ["Pragmatic.Imaging", "SkiaSharp", "Magick.NET", "NetVips"];

    public static IImagingLibrary Create(string name) => name switch
    {
        "Pragmatic.Imaging" => new PragmaticLibrary(),
        "SkiaSharp" => new SkiaSharpLibrary(),
        "Magick.NET" => new MagickLibrary(),
        "NetVips" => new NetVipsLibrary(),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Not a library this comparison knows."),
    };
}
