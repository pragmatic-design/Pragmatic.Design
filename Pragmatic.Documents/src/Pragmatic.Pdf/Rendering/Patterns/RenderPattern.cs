using System.Numerics;

namespace Pragmatic.Pdf.Rendering.Patterns;

/// <summary>
///     A pattern selected as a colour (ISO 32000-1 §8.7.3): what it paints, placed by <see cref="ToDevice" />, the pattern
///     matrix followed by the matrix of the content stream that selected it as that stream began (the pattern does not move
///     with a later <c>cm</c>).
/// </summary>
internal abstract class RenderPattern(Matrix3x2 toDevice)
{
    public Matrix3x2 ToDevice { get; } = toDevice;
}
