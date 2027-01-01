namespace Pragmatic.Documents.Model;

/// <summary>
///     Text or an image painted on every page of a section or document, such as «DRAFT» across the page or a logo behind the
///     content. Exactly one of <see cref="Text" /> and <see cref="Image" /> is set.
/// </summary>
public sealed record Watermark
{
    /// <summary>The text to paint; null when the watermark is an image.</summary>
    public string? Text { get; init; }

    /// <summary>The image to paint, named as <see cref="ImageNode.Source" /> names one; null when the watermark is text.</summary>
    public string? Image { get; init; }

    /// <summary>How opaque it is, from 0 (invisible) to 1 (solid). Default: 0.15.</summary>
    public double Opacity { get; init; } = 0.15;

    /// <summary>The angle it is turned by, in degrees, counter-clockwise, about its own centre. Default: 45.</summary>
    public double Rotation { get; init; } = 45;

    /// <summary>Where it sits inside the page's margins, before it is turned. Default: the centre.</summary>
    public WatermarkAnchor Anchor { get; init; } = WatermarkAnchor.Center;

    /// <summary>
    ///     For text, the font size in points (default 72); for an image, its width in mm (default: its pixel size at 72 dpi),
    ///     the height following the aspect ratio.
    /// </summary>
    public double? Size { get; init; }

    /// <summary>The colour of the text, as <see cref="NodeStyle.Color" /> takes it. Default: grey, <c>#808080</c>.</summary>
    public string? Color { get; init; }

    /// <summary>Under the content, or over it. Default: under.</summary>
    public WatermarkLayer Layer { get; init; } = WatermarkLayer.BehindContent;
}
