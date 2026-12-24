namespace Pragmatic.Imaging.Codecs.Fonts;

/// <summary>
///     The fonts the library carries, so a render never depends on what the machine has installed: Noto Sans
///     Regular and Bold (SIL Open Font License 1.1, see <c>THIRD-PARTY-NOTICES.md</c>), the first family of the
///     PDF renderer's fallback list. A collection lists them after the machine's fonts, so a machine with fonts of
///     its own renders with those and a machine with none still renders.
/// </summary>
internal static class PackagedFonts
{
    private static readonly Lazy<FontFace[]> Shared = new(Load);

    public static IReadOnlyList<FontFace> Faces => Shared.Value;

    private static FontFace[] Load() =>
    [
        new("packaged:NotoSans-Regular.ttf", "Noto Sans", "Regular", 400, false, true, () => Read("NotoSans-Regular.ttf")),
        new("packaged:NotoSans-Bold.ttf", "Noto Sans", "Bold", 700, false, true, () => Read("NotoSans-Bold.ttf")),
    ];

    private static byte[] Read(string name)
    {
        using var stream = typeof(PackagedFonts).Assembly.GetManifestResourceStream("Pragmatic.Imaging.Codecs.Fonts." + name)
                           ?? throw new InvalidOperationException($"The packaged font {name} is missing from the assembly.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
