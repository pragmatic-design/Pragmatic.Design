using System.Collections.Concurrent;
using System.Numerics;
using Pragmatic.Imaging.Codecs.Fonts;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     A font to draw text with: TrueType or OpenType, with TrueType or CFF outlines. <see cref="Default" /> and
///     <see cref="DefaultBold" /> are Noto Sans, which this package carries, so text never depends on the fonts a machine
///     has. A font can be shared between threads; it keeps the outline of each glyph it has drawn.
/// </summary>
public sealed class Font
{
    private static readonly Lazy<Font> Regular = new(() => Packaged("NotoSans-Regular.ttf"));
    private static readonly Lazy<Font> Bold = new(() => Packaged("NotoSans-Bold.ttf"));

    private readonly ConcurrentDictionary<ushort, VectorPath> _outlines = new();

    // The parser reads some tables on first use without a lock; a glyph not yet cached is read under this one.
    private readonly Lock _reading = new();

    private Font(TrueTypeFont parsed)
    {
        Parsed = parsed;
        // Load the kerning now, on one thread, so the parser's lazy load is never raced.
        parsed.Kerning(0, 0);
    }

    /// <summary>Noto Sans Regular, carried by this package.</summary>
    public static Font Default => Regular.Value;

    /// <summary>Noto Sans Bold, carried by this package.</summary>
    public static Font DefaultBold => Bold.Value;

    /// <summary>The family name the font gives itself.</summary>
    public string Family => Parsed.FamilyName;

    /// <summary>The weight class of its <c>OS/2</c> table: 400 regular, 700 bold.</summary>
    public int Weight => Parsed.WeightClass;

    public bool IsItalic => Parsed.IsItalic;

    internal TrueTypeFont Parsed { get; }

    /// <summary>A font from the bytes of a <c>.ttf</c> or <c>.otf</c> file.</summary>
    /// <exception cref="ArgumentException">Thrown when the bytes are not a font this reader can draw: not a font, a collection, or one without outlines.</exception>
    public static Font FromBytes(ReadOnlyMemory<byte> data)
    {
        TrueTypeFont parsed;
        try
        {
            parsed = TrueTypeFont.Parse(data);
        }
        catch (FontFormatException exception)
        {
            throw new ArgumentException(exception.Message, nameof(data), exception);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new ArgumentException("A table of the font is shorter than its format says.", nameof(data), exception);
        }

        if (!parsed.HasGlyphOutlines)
            throw new ArgumentException("The font has no glyph outlines to draw.", nameof(data));
        return new Font(parsed);
    }

    /// <summary>A font read from a <c>.ttf</c> or <c>.otf</c> file.</summary>
    /// <exception cref="ArgumentException">Thrown when the file is not a font this reader can draw.</exception>
    public static Font FromFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return FromBytes(File.ReadAllBytes(path));
    }

    /// <summary>The outline of a glyph in font units, y up, read once.</summary>
    internal VectorPath Outline(ushort glyph)
    {
        if (_outlines.TryGetValue(glyph, out var outline))
            return outline;
        lock (_reading)
        {
            if (_outlines.TryGetValue(glyph, out outline))
                return outline;
            outline = new VectorPath();
            Parsed.AppendOutline(glyph, outline, Matrix3x2.Identity);
            _outlines[glyph] = outline;
            return outline;
        }
    }

    private static Font Packaged(string name)
    {
        using var stream = typeof(Font).Assembly.GetManifestResourceStream("Pragmatic.Imaging.Codecs.Fonts." + name)
            ?? throw new InvalidOperationException($"The packaged font {name} is missing from the assembly.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return new Font(TrueTypeFont.Parse(bytes));
    }
}
