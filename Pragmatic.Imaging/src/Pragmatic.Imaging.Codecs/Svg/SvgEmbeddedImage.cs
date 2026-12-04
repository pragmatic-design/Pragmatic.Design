namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     What an <c>image</c> element's data URI holds: a raster image, decoded to 8-bit RGBA, or an SVG file, read and not
///     yet drawn, since the size it is drawn at depends on where it goes. <see cref="Width" /> and <see cref="Height" /> are
///     its intrinsic size: pixels for a raster, user units for an SVG file.
/// </summary>
internal sealed class SvgEmbeddedImage : IDisposable
{
    private SvgEmbeddedImage(PixelBuffer? raster, SvgElement? root, List<string> sheets, float width, float height)
    {
        Raster = raster;
        Root = root;
        Sheets = sheets;
        Width = width;
        Height = height;
    }

    public PixelBuffer? Raster { get; }

    public SvgElement? Root { get; }

    public List<string> Sheets { get; }

    public float Width { get; }

    public float Height { get; }

    public static SvgEmbeddedImage FromRaster(PixelBuffer raster) => new(raster, null, [], raster.Width, raster.Height);

    public static SvgEmbeddedImage FromSvg(SvgElement root, List<string> sheets, float width, float height) => new(null, root, sheets, width, height);

    public void Dispose() => Raster?.Dispose();
}
