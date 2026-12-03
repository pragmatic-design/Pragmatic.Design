using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Formats;

/// <summary>
///     The ICO, TGA, PNM and QOI files of <c>References/Ico</c>, <c>Tga</c>, <c>Pnm</c> and <c>Qoi</c>, with their provenance
///     in each directory's manifest, and what each is expected to decode to: <c>&lt;file&gt;.png</c>, Pillow's reading as
///     RGBA, or <c>&lt;file&gt;.samples</c>, the 16-bit samples the script wrote.
/// </summary>
internal static class FormatFiles
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "References");

    /// <summary>Every reference file of one kind, by its path under <c>References</c>, such as <c>Tga/rgb.tga</c>.</summary>
    public static TheoryData<string> Of(string kind)
    {
        var names = new TheoryData<string>();
        foreach (var path in Directory.EnumerateFiles(Path.Combine(Root, kind)).Order(StringComparer.Ordinal))
        {
            if (Path.GetExtension(path) is ".png" or ".samples" or ".json")
                continue;
            names.Add($"{kind}/{Path.GetFileName(path)}");
        }

        return names;
    }

    public static byte[] Read(string name) => File.ReadAllBytes(Path.Combine(Root, name));

    /// <summary>The 16-bit samples the file holds, little-endian, or null when Pillow's reading as RGBA stands for it.</summary>
    public static byte[]? Samples(string name)
    {
        var path = Path.Combine(Root, name + ".samples");
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    /// <summary>
    ///     The RGBA pixels the file should decode to. A cursor has none of its own: Pillow drops a 32-bit cursor's alpha, and
    ///     each one here is held to the icon it was made from.
    /// </summary>
    public static byte[] Rgba(string name)
    {
        var expected = name.EndsWith(".cur", StringComparison.Ordinal) ? Path.ChangeExtension(name, ".ico") : name;
        using var image = PngDecoder.Decode(Read(expected + ".png"));
        image.Format.Should().Be(PixelFormat.Rgba8);
        return image.Pixels.ToArray();
    }
}
