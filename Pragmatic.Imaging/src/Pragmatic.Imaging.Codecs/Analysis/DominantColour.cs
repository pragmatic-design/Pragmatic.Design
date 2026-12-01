namespace Pragmatic.Imaging.Codecs.Analysis;

/// <summary>A colour an image is made of, and the share of its visible pixels nearest to it, 0 to 1.</summary>
public readonly record struct DominantColour(Rgba Colour, double Share);
