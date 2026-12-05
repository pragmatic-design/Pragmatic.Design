using System.Runtime.CompilerServices;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Libraries;

/// <summary>The libraries compared, by the name the benchmark rows and the report use.</summary>
/// <remarks>
///     ImageSharp is not among them, by the owner's decision of 2026-11-28: 3.2 and later fail the build without a Six
///     Labors licence key, and 3.1.12, the last without that check, carries six security advisories fixed only from 3.2.
/// </remarks>
public static class ImagingLibraries
{
    public static readonly string[] Names = ["Pragmatic.Imaging", "SkiaSharp", "Magick.NET", "NetVips"];

    // Each library is constructed in a method of its own, kept out of this one: compiling a `new` of every class here
    // loaded the assemblies their fields name, so the memory measure of one library held all four (#1048).
    public static IImagingLibrary Create(string name) => name switch
    {
        "Pragmatic.Imaging" => Pragmatic(),
        "SkiaSharp" => Skia(),
        "Magick.NET" => Magick(),
        "NetVips" => Vips(),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Not a library this comparison knows."),
    };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IImagingLibrary Pragmatic() => new PragmaticLibrary();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IImagingLibrary Skia() => new SkiaSharpLibrary();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IImagingLibrary Magick() => new MagickLibrary();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IImagingLibrary Vips() => new NetVipsLibrary();
}
