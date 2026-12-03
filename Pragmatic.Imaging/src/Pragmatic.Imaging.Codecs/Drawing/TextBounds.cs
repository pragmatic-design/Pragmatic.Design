namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     The space a text takes, in pixels: <see cref="Width" /> the advance of its widest line, <see cref="Height" /> from the
///     font's ascender over the first line to its descender under the last, and <see cref="Ascent" /> from that top to the
///     first baseline.
/// </summary>
public readonly record struct TextBounds(float Width, float Height, float Ascent);
