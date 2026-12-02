namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     A line of a flattened path inside the image, top end first: <see cref="Winding" /> is +1 when the path ran down it,
///     −1 when it ran up. <see cref="Slope" /> is the change of x for one pixel down.
/// </summary>
internal readonly record struct EdgeLine(float X0, float Y0, float X1, float Y1, float Slope, float Winding);
