using System.Collections.Concurrent;
using System.Numerics;
using Pragmatic.Imaging.Codecs.Fonts;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     A font to draw text with: TrueType or OpenType, with TrueType or CFF outlines. <see cref="Default" /> and
///     <see cref="DefaultBold" /> are Noto Sans, which this package carries, so text never depends on the fonts a machine
///     has. A font can be shared between threads; it keeps the outline of each glyph it has drawn, and up to four megabytes
///     of their coverage at the sizes and positions it has drawn them.
/// </summary>
public sealed class Font
{
    private static readonly Lazy<Font> Regular = new(() => Packaged("NotoSans-Regular.ttf"));
    private static readonly Lazy<Font> Bold = new(() => Packaged("NotoSans-Bold.ttf"));

    // The coverage a font keeps of the glyphs it has drawn, at most this many bytes of it: past it the masks are dropped
    // and drawn again as text asks for them.
    internal const long MaskBudget = 4 << 20;

    private readonly ConcurrentDictionary<ushort, VectorPath> _outlines = new();
    private readonly ConcurrentDictionary<GlyphKey, GlyphMask> _masks = new();
    private long _maskBytes;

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

    /// <summary>The bytes of coverage the font keeps, counted as masks are added and reset when they are dropped.</summary>
    internal long KeptMaskBytes => Interlocked.Read(ref _maskBytes);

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

    /// <summary>
    ///     The coverage of a glyph at <paramref name="size" /> pixels to the em, its origin <paramref name="quarter" />
    ///     quarter-pixels into a pixel (x × 4 + y), worked out once and kept within the font's budget.
    /// </summary>
    internal GlyphMask Mask(ushort glyph, float size, int quarter)
    {
        var key = new GlyphKey(glyph, size, (byte)quarter);
        if (_masks.TryGetValue(key, out var mask))
            return mask;

        mask = GlyphRasterizer.Rasterize(Outline(glyph), size / Parsed.UnitsPerEm, (quarter >> 2) / 4f, (quarter & 3) / 4f);
        if (Interlocked.Add(ref _maskBytes, (long)mask.Width * mask.Height) > MaskBudget)
        {
            // Threads that cross the budget together may each clear: the masks are rebuilt either way, and the count only
            // ever overstates what is kept.
            _masks.Clear();
            Interlocked.Exchange(ref _maskBytes, (long)mask.Width * mask.Height);
        }

        return _masks.GetOrAdd(key, mask);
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
