namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>Where a watermark goes: anchored to a side, a corner or the centre, a margin in from the edge, or tiled.</summary>
public enum WatermarkPosition
{
    TopLeft = 0,
    Top = 1,
    TopRight = 2,
    Left = 3,
    Center = 4,
    Right = 5,
    BottomLeft = 6,
    Bottom = 7,
    BottomRight = 8,

    /// <summary>Repeated across the image from the top-left corner, the margin before the first and between each.</summary>
    Tiled = 9,
}
