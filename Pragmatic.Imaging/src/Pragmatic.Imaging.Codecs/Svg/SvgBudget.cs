namespace Pragmatic.Imaging.Codecs.Svg;

/// <summary>
///     What one file may still draw: elements, and pixels of the layers and images it makes. Shared by an SVG image a file
///     embeds, so that nesting files multiplies nothing.
/// </summary>
internal sealed class SvgBudget(int elements, long pixels)
{
    private int _elements = elements;
    private long _pixels = pixels;

    /// <summary>Counts one element drawn.</summary>
    /// <exception cref="ImageDecodeException">More elements than the file may draw.</exception>
    public void Draw()
    {
        if (--_elements < 0)
            throw new ImageDecodeException($"SVG: the file draws more than {SvgDecoder.MaxElementsDrawn} elements.");
    }

    /// <summary>Counts pixels held by a layer or an image.</summary>
    /// <exception cref="ImageDecodeException">More pixels than the file's layers may cover.</exception>
    public void Charge(long pixels)
    {
        _pixels -= pixels;
        if (_pixels < 0)
            throw new ImageDecodeException($"SVG: the file's layers cover more than {SvgDecoder.MaxLayerPixels} pixels.");
    }
}
