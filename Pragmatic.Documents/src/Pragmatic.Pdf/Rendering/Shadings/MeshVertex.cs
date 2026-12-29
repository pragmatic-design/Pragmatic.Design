using System.Numerics;

namespace Pragmatic.Pdf.Rendering.Shadings;

/// <summary>A vertex of a mesh shading: where it is, and its colour as straight RGB, 0 to 255 a channel.</summary>
internal readonly record struct MeshVertex(Vector2 Point, Vector3 Colour);
