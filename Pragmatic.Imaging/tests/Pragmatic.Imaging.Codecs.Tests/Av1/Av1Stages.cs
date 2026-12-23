using System.IO.Compression;
using Pragmatic.Imaging.Codecs.Av1.Decoding;

namespace Pragmatic.Imaging.Codecs.Tests.Av1;

/// <summary>
///     libaom's frame after each stage of decoding a reference: <c>*.recon.gz</c> before the loop filters, then
///     <c>.deblocked</c>, <c>.cdef</c>, <c>.upscaled</c> and <c>.filtered</c>. A stage that did not change the frame has
///     no file, so the frame after it is the last one written before it.
/// </summary>
internal static class Av1Stages
{
    public const string Recon = "recon";
    public const string Deblocked = "deblocked";
    public const string Cdef = "cdef";
    public const string Upscaled = "upscaled";
    public const string Filtered = "filtered";

    private static readonly string[] Order = [Recon, Deblocked, Cdef, Upscaled, Filtered];

    /// <summary>The 8-bit references, which the managed decoder reconstructs.</summary>
    public static TheoryData<string> EightBit()
    {
        var names = new TheoryData<string>();
        foreach (var name in Av1References.All())
        {
            if (Av1ObuReader.Read(Av1References.Obus(name)).Sequence.BitDepth == 8)
                names.Add(name);
        }

        return names;
    }

    /// <summary>Each plane of libaom's frame after <paramref name="stage" />, row by row, one byte a sample.</summary>
    public static byte[] Expected(string name, string stage)
    {
        for (var i = Array.IndexOf(Order, stage); i >= 0; i--)
        {
            var path = Path.Combine(Av1References.Directory, $"{name}.{Order[i]}.gz");
            if (!File.Exists(path))
                continue;
            using var stream = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }

        throw new FileNotFoundException($"{name} has no reconstructed frame.");
    }

    /// <summary>Whether a stage after the reconstruction changed the frame, which libaom's files say.</summary>
    public static bool Changes(string name, string stage) =>
        File.Exists(Path.Combine(Av1References.Directory, $"{name}.{stage}.gz"));

    /// <summary>
    ///     The first sample that differs from <paramref name="expected" />, with its plane and place, and how many differ in
    ///     all; null when the frame is libaom's, the length included.
    /// </summary>
    public static string? FirstDifference(Av1Frame picture, byte[] expected)
    {
        var length = 0;
        for (var plane = 0; plane < picture.Planes; plane++)
            length += picture.Width[plane] * picture.Height[plane];
        if (length != expected.Length)
            return $"libaom's frame has {expected.Length} samples, the managed one {length}";

        string? first = null;
        var differing = 0;
        var at = 0;
        for (var plane = 0; plane < picture.Planes; plane++)
        for (var y = 0; y < picture.Height[plane]; y++)
        for (var x = 0; x < picture.Width[plane]; x++, at++)
        {
            var managed = picture.Samples[plane][y * picture.Stride[plane] + x];
            if (managed == expected[at])
                continue;
            differing++;
            first ??= $"plane {plane} at ({x}, {y}): libaom {expected[at]}, managed {managed}";
        }

        return first is null ? null : $"{first}; {differing} samples differ";
    }
}
