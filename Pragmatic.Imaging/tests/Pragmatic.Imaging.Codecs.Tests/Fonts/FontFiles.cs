namespace Pragmatic.Imaging.Codecs.Tests.Fonts;

/// <summary>
///     The fonts the font tests read: DejaVu Sans and DejaVu Sans Bold (TrueType), and Pragmatic CFF Test Sans (CFF outlines),
///     made by <c>scripts/visual-references.py fonts</c>; plus the Windows faces the spike's tests read, where this is Windows.
/// </summary>
internal static class FontFiles
{
    public static string Directory => Path.Combine(AppContext.BaseDirectory, "References", "Fonts");

    public static string Regular => Path.Combine(Directory, "DejaVuSans.ttf");

    public static string Bold => Path.Combine(Directory, "DejaVuSans-Bold.ttf");

    public static string Cff => Path.Combine(Directory, "PragmaticCffTestSans.otf");

    /// <summary>The TrueType fonts every platform has here, then the Windows ones when they are installed.</summary>
    public static TheoryData<string> TrueType()
    {
        var data = new TheoryData<string> { Regular, Bold };
        foreach (var file in new[] { "arial.ttf", "segoeui.ttf", "times.ttf", "consola.ttf" })
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts", file);
            if (File.Exists(path))
                data.Add(path);
        }

        return data;
    }
}
