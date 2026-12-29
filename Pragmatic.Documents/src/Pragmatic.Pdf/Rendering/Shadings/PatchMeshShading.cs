using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering.Shadings;

/// <summary>
///     A Coons (ISO 32000-1 §8.7.4.5.7, type 6) or tensor-product (§8.7.4.5.8, type 7) patch mesh: each patch a surface
///     bounded by four cubic curves, its colour mixed between its corners'. A patch is drawn as a grid of triangles fine
///     enough that each spans a few device pixels.
/// </summary>
internal sealed class PatchMeshShading(RenderColourSpace space, Rgba? background, Vector4? box, List<TensorPatch> patches)
    : Shading(space, background, box)
{
    public const int MaxPatches = 1 << 16;
    private const int MaxSteps = 64;
    private const float PixelsPerStep = 4f;

    // The edge of the patch before that a flag of 1, 2 or 3 shares: D2 (p03 to p33), C2 (p33 to p30), D1 (p30 to p00).
    private static readonly int[] EdgeOne = [3, 7, 11, 15];
    private static readonly int[] EdgeTwo = [15, 14, 13, 12];
    private static readonly int[] EdgeThree = [12, 8, 4, 0];

    /// <summary>The patches of the stream, each flag 1 to 3 taking one edge of the patch before as its first.</summary>
    public static List<TensorPatch> Read(MeshStream stream, bool tensor)
    {
        var patches = new List<TensorPatch>();
        TensorPatch? previous = null;
        while (patches.Count < MaxPatches && !stream.AtEnd)
        {
            if (!stream.Flag(out var flag))
                break;
            if (flag != 0 && previous is null)
                flag = 0; // the first patch has nothing to share an edge with
            var points = new Vector2[16];
            var corners = new Vector3[4];
            var boundary = TensorPatch.Boundary;
            var start = 0;
            if (flag != 0)
            {
                // The shared edge, in the order it runs from the new patch's p00 to its p03, and its two corner colours.
                var edge = flag switch
                {
                    1 => EdgeOne,
                    2 => EdgeTwo,
                    _ => EdgeThree,
                };
                for (var i = 0; i < 4; i++)
                    points[boundary[i]] = previous!.Points[edge[i]];
                (corners[0], corners[1]) = flag switch
                {
                    1 => (previous!.Corners[1], previous.Corners[2]),
                    2 => (previous!.Corners[2], previous.Corners[3]),
                    _ => (previous!.Corners[3], previous.Corners[0]),
                };
                start = 4;
            }

            for (var i = start; i < 12; i++)
            {
                if (!stream.Point(out points[boundary[i]]))
                    return patches;
            }

            if (tensor)
            {
                foreach (var i in TensorPatch.Inner)
                {
                    if (!stream.Point(out points[i]))
                        return patches;
                }
            }
            else
            {
                TensorPatch.FillCoonsInterior(points);
            }

            for (var c = flag == 0 ? 0 : 2; c < 4; c++)
            {
                if (!stream.Colour(out corners[c]))
                    return patches;
            }

            stream.Align();
            previous = new TensorPatch(points, corners);
            patches.Add(previous);
        }

        return patches;
    }

    public override void Paint(PixelBuffer layer, int left, int top, Matrix3x2 toDevice, PdfReadBudget budget)
    {
        var grid = new MeshVertex[(MaxSteps + 1) * (MaxSteps + 1)];
        foreach (var patch in patches)
        {
            budget.CheckTime();
            var steps = Steps(patch, toDevice);
            var stride = steps + 1;
            for (var i = 0; i <= steps; i++)
            {
                for (var j = 0; j <= steps; j++)
                {
                    var (u, v) = ((float)i / steps, (float)j / steps);
                    grid[i * stride + j] = new MeshVertex(Vector2.Transform(patch.At(u, v), toDevice), patch.ColourAt(u, v));
                }
            }

            for (var i = 0; i < steps; i++)
            {
                for (var j = 0; j < steps; j++)
                {
                    var (a, b, c, d) = (grid[i * stride + j], grid[(i + 1) * stride + j], grid[(i + 1) * stride + j + 1], grid[i * stride + j + 1]);
                    GouraudTriangles.Fill(layer, left, top, a, b, c);
                    GouraudTriangles.Fill(layer, left, top, a, c, d);
                }
            }
        }
    }

    // As many steps along each side as the patch's control polygon is long in pixels over a few, within limits.
    private static int Steps(TensorPatch patch, Matrix3x2 toDevice)
    {
        var longest = 0f;
        for (var i = 0; i < 4; i++)
        {
            var (along, across) = (0f, 0f);
            for (var j = 0; j < 3; j++)
            {
                along += Vector2.Distance(Vector2.Transform(patch.Points[4 * i + j], toDevice), Vector2.Transform(patch.Points[4 * i + j + 1], toDevice));
                across += Vector2.Distance(Vector2.Transform(patch.Points[4 * j + i], toDevice), Vector2.Transform(patch.Points[4 * (j + 1) + i], toDevice));
            }

            longest = MathF.Max(longest, MathF.Max(along, across));
        }

        return float.IsFinite(longest) ? Math.Clamp((int)MathF.Ceiling(longest / PixelsPerStep), 1, MaxSteps) : 1;
    }
}
