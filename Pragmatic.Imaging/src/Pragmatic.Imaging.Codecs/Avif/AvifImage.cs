namespace Pragmatic.Imaging.Codecs.Avif;

/// <summary>
///     What the container of an AVIF still image says about its primary item: the size its <c>ispe</c> property gives, its
///     AV1 configuration, bit depth and colour, where its AV1 payload is, and every item of the file with the references
///     between them, so that an alpha plane (<c>auxl</c>) or the EXIF and XMP describing the image (<c>cdsc</c>) can be
///     found.
/// </summary>
/// <param name="Width">The width, from <c>ispe</c>.</param>
/// <param name="Height">The height, from <c>ispe</c>.</param>
/// <param name="Configuration">The <c>av1C</c> property.</param>
/// <param name="BitDepth">The bits per channel: <c>pixi</c>'s first channel when there is one, else what <c>av1C</c> gives.</param>
/// <param name="Colour">The <c>colr</c> properties, or <see cref="AvifColour.Unspecified" />.</param>
/// <param name="Primary">The primary item, whose data is the AV1 payload.</param>
/// <param name="Items">Every item, the primary one included.</param>
/// <param name="References">Every reference between items, from <c>iref</c>.</param>
/// <param name="Transform">The primary item's <c>clap</c>, <c>irot</c> and <c>imir</c> properties.</param>
/// <param name="Alpha">The primary image's alpha plane, an <c>av01</c> auxiliary image (<c>auxl</c>, <c>auxC</c> naming alpha); null when it has none.</param>
/// <param name="AlphaPremultiplied">Whether a <c>prem</c> reference says the colour was multiplied by that alpha.</param>
internal sealed record AvifImage(
    int Width,
    int Height,
    Av1Configuration Configuration,
    int BitDepth,
    AvifColour Colour,
    AvifItem Primary,
    IReadOnlyList<AvifItem> Items,
    IReadOnlyList<AvifReference> References,
    AvifTransform Transform,
    AvifItem? Alpha,
    bool AlphaPremultiplied)
{
    /// <summary>The items that reference the primary one with <paramref name="type" />, in the order the file lists them.</summary>
    public IEnumerable<AvifItem> Referencing(string type) =>
        References.Where(r => r.Type == type && r.To.Contains(Primary.Id))
            .Select(r => Items.FirstOrDefault(i => i.Id == r.From))
            .OfType<AvifItem>();
}
