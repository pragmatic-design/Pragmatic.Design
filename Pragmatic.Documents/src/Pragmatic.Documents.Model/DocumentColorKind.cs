namespace Pragmatic.Documents.Model;

/// <summary>How a <see cref="DocumentColor" /> is printed.</summary>
public enum DocumentColorKind
{
    /// <summary>Red, green and blue, for a screen and for PDF/A.</summary>
    Rgb,

    /// <summary>Cyan, magenta, yellow and black process inks, for print.</summary>
    Cmyk,

    /// <summary>A named ink printed on its own plate (a spot colour), at a tint, with the process colour that stands for it.</summary>
    Spot,
}
