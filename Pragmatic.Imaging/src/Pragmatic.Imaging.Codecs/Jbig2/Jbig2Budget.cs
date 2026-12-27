namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     What decoding one JBIG2 page may cost. A page or region is refused past <c>maxPixels</c> before anything is
///     allocated for it; the regions decoded may add up to eight times that, enough for a page built of overlapping
///     regions and not for a stream that declares the same large region a thousand times in a few bytes each. The
///     checkpoint runs after each decoded row, for a caller that bounds the time too.
/// </summary>
internal sealed class Jbig2Budget(long maxPixels, Action? checkpoint)
{
    private const int Pages = 8;
    private readonly long _allowance = maxPixels > long.MaxValue / Pages ? long.MaxValue : maxPixels * Pages;
    private long _spent;

    public long MaxPixels => maxPixels;

    /// <summary>Throws unless a <paramref name="width" /> x <paramref name="height" /> bitmap is within the limit.</summary>
    public void CheckArea(long width, long height, string what)
    {
        if (width > int.MaxValue || height > int.MaxValue || width * height > maxPixels)
            throw new ImageDecodeException($"JBIG2: {what} of {width} x {height} pixels is past the limit of {maxPixels} pixels.");
    }

    /// <summary>Counts a region about to be decoded against the pages' worth the regions may add up to.</summary>
    public void Spend(long pixels)
    {
        if (pixels > _allowance - _spent)
            throw new ImageDecodeException($"JBIG2: the regions add up to more than {Pages} times the limit of {maxPixels} pixels.");
        _spent += pixels;
    }

    public void Row() => checkpoint?.Invoke();
}
