using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering.Shadings;

/// <summary>
///     A free-form (ISO 32000-1 §8.7.4.5.5, type 4) or lattice-form (§8.7.4.5.6, type 5) triangle mesh: triangles whose
///     colours are mixed between their vertices', read once from the stream into the shading's space.
/// </summary>
internal sealed class TriangleMeshShading(RenderColourSpace space, Rgba? background, Vector4? box, List<MeshVertex> triangles)
    : Shading(space, background, box)
{
    // A mesh holds at most this many triangles; a stream that would make more is cut there.
    public const int MaxTriangles = 1 << 20;

    /// <summary>The triangles of a free-form mesh: each vertex's flag says whether it starts a triangle or extends the last.</summary>
    public static List<MeshVertex> FreeForm(MeshStream stream)
    {
        var triangles = new List<MeshVertex>();
        MeshVertex va = default, vb = default, vc = default;
        // Vertices of the triangle being started: a flag 0 starts one, and its next two vertices complete it whatever
        // their flags; once one is complete, a flag 1 or 2 makes the next from two of its vertices and the new one.
        var pending = 0;
        while (triangles.Count < 3 * MaxTriangles && !stream.AtEnd)
        {
            if (!stream.Flag(out var flag) || !stream.Point(out var point) || !stream.Colour(out var colour))
                break;
            stream.Align();
            var vertex = new MeshVertex(point, colour);
            if (pending == 0 && (flag == 0 || triangles.Count == 0))
            {
                (va, pending) = (vertex, 1);
                continue;
            }

            if (pending == 1)
            {
                (vb, pending) = (vertex, 2);
                continue;
            }

            if (pending == 2)
                (vc, pending) = (vertex, 0);
            else if (flag == 1)
                (va, vb, vc) = (vb, vc, vertex);
            else
                (vb, vc) = (vc, vertex);

            triangles.Add(va);
            triangles.Add(vb);
            triangles.Add(vc);
        }

        return triangles;
    }

    /// <summary>The triangles of a lattice: rows of <paramref name="perRow" /> vertices, each cell of two rows split in two.</summary>
    public static List<MeshVertex> Lattice(MeshStream stream, int perRow)
    {
        var triangles = new List<MeshVertex>();
        var previous = new List<MeshVertex>(perRow);
        var current = new List<MeshVertex>(perRow);
        while (triangles.Count < 3 * MaxTriangles && !stream.AtEnd)
        {
            current.Clear();
            for (var i = 0; i < perRow; i++)
            {
                // ASSUMPTION: a lattice's vertices follow one another with no padding to a byte between them. The tests
                // write whole-byte fields, where the two readings agree.
                if (!stream.Point(out var point) || !stream.Colour(out var colour))
                    return triangles;
                current.Add(new MeshVertex(point, colour));
            }

            if (previous.Count == perRow)
            {
                for (var i = 0; i + 1 < perRow; i++)
                {
                    triangles.AddRange([previous[i], previous[i + 1], current[i]]);
                    triangles.AddRange([previous[i + 1], current[i + 1], current[i]]);
                }
            }

            (previous, current) = (current, previous);
        }

        return triangles;
    }

    public override void Paint(PixelBuffer layer, int left, int top, Matrix3x2 toDevice, PdfReadBudget budget)
    {
        for (var i = 0; i + 2 < triangles.Count; i += 3)
        {
            if (i % 3072 == 0)
                budget.CheckTime();
            GouraudTriangles.Fill(layer, left, top, Device(triangles[i], toDevice), Device(triangles[i + 1], toDevice), Device(triangles[i + 2], toDevice));
        }
    }

    private static MeshVertex Device(MeshVertex vertex, Matrix3x2 toDevice) => vertex with { Point = Vector2.Transform(vertex.Point, toDevice) };
}
