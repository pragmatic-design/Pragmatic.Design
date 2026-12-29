namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     A decoded JPEG 2000 image: the size of its area on the reference grid, its components, and what a JP2 file says of
///     them: their colour space, the ICC profile it holds, and which component is opacity. A palette is already applied,
///     and the components are in colour order, opacity last. Disposing it gives the samples the decoder rented back to the
///     pool, so a caller that is done with the pixels disposes it, and one that keeps them leaves them to the collector.
/// </summary>
internal sealed class Jpeg2000Image(int width, int height, Jpeg2000Component[] components) : IDisposable
{
    public int Width => width;
    public int Height => height;
    public IReadOnlyList<Jpeg2000Component> Components => components;

    /// <summary>Where the image area starts on the reference grid, which a subsampled component's samples are placed against.</summary>
    public long X0 { get; init; }

    public long Y0 { get; init; }

    public Jpeg2000ColourSpace ColourSpace { get; init; }

    /// <summary>The enumerated colour space of the file, 0 when it gives none.</summary>
    public int EnumeratedColourSpace { get; init; }

    /// <summary>The ICC profile of the file, when its colour is described by one.</summary>
    public byte[]? IccProfile { get; init; }

    /// <summary>The index of the opacity component, or -1 when the image has none.</summary>
    public int Opacity { get; init; } = -1;

    /// <summary>Whether the colour components are premultiplied by <see cref="Opacity" />.</summary>
    public bool IsPremultiplied { get; init; }

    public void Dispose()
    {
        foreach (var component in components)
            component.Return();
    }
}
