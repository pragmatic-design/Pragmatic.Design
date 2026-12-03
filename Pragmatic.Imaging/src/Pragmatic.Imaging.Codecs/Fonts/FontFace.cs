namespace Pragmatic.Imaging.Codecs.Fonts;

/// <summary>One font face: where it comes from and what it is, read from its names and <c>OS/2</c> table alone.</summary>
internal sealed class FontFace
{
    private readonly Func<byte[]> _read;
    private TrueTypeFont? _font;

    public FontFace(string path, string family, string subfamily, int weight, bool italic, bool hasTrueTypeOutlines)
        : this(path, family, subfamily, weight, italic, hasTrueTypeOutlines, () => File.ReadAllBytes(path))
    {
    }

    /// <summary>A face read some other way than from a file: <paramref name="path" /> names it, <paramref name="read" /> gives the whole font file.</summary>
    public FontFace(string path, string family, string subfamily, int weight, bool italic, bool hasTrueTypeOutlines, Func<byte[]> read)
    {
        Path = path;
        Family = family;
        Subfamily = subfamily;
        Weight = weight;
        Italic = italic;
        HasTrueTypeOutlines = hasTrueTypeOutlines;
        _read = read;
    }

    public string Path { get; }

    public string Family { get; }

    public string Subfamily { get; }

    public int Weight { get; }

    public bool Italic { get; }

    public bool HasTrueTypeOutlines { get; }

    /// <summary>True for a face the library carries rather than one the machine has.</summary>
    public bool IsPackaged => Path.StartsWith("packaged:", StringComparison.Ordinal);

    /// <summary>The parsed font, read from disk on first use and kept for the process.</summary>
    public TrueTypeFont Load()
    {
        var font = _font;
        if (font is null)
        {
            font = TrueTypeFont.Parse(_read());
            _font = font;
        }

        return font;
    }
}
