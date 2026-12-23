// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
using System.Buffers;
using Pragmatic.Imaging.Codecs.Av1.Decoding;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     Chooses the loop restoration of a key frame and applies it, as libaom's <c>av1_pick_filter_restoration</c> does: on
///     the frame CDEF left, each unit of each plane is searched for its best self-guided and its best Wiener filter
///     (<see cref="Av1SelfGuidedSearch" />, <see cref="Av1WienerSearch" />); then each plane takes the frame type, none,
///     Wiener only, self-guided only or switchable, whose units, each taking its cheapest choice, cost least in error plus λ
///     times bits.
/// </summary>
/// <remarks>
///     A unit's filter reads the frame as CDEF left it and the deblocked frame between stripes, never another unit's
///     output, as the decoder filters it (<see cref="Av1RestorationPlane" />): its error is its own, and the frame's is
///     their sum. The bits are estimated in the units' raster order from the default CDFs; the tiles write the same choices
///     in their own order, with their own CDFs and references (<see cref="Av1TileEncoder.Write" />).
/// </remarks>
internal sealed partial class Av1RestorationSearch
{
    /// <summary>lr_type: no unit of the plane is restored.</summary>
    public const int FrameNone = 0;

    /// <summary>lr_type: each unit is restored by the Wiener filter or not at all, <c>RESTORE_WIENER</c>.</summary>
    public const int FrameWiener = 1;

    /// <summary>lr_type: each unit is restored by the self-guided filter or not at all, <c>RESTORE_SGRPROJ</c>.</summary>
    public const int FrameSelfGuided = 2;

    /// <summary>lr_type: each unit chooses none, Wiener or self-guided, <c>RESTORE_SWITCHABLE</c>.</summary>
    public const int FrameSwitchable = 3;

    private const int Values = Av1TileDecoder.RestorationUnitValues;

    private readonly int[] _types = new int[3];
    private readonly int[] _sizes = new int[3];
    private readonly int[] _cols = new int[3];
    private readonly int[] _rows = new int[3];
    private readonly int[][] _units = [[], [], []];
    private readonly Av1Planes _cdef = new();
    private readonly Av1ParallelRunner _runner = new();

    // What each worker of the runner searches and restores a unit with.
    private readonly Av1RestorationWindows[] _windows = new Av1RestorationWindows[Av1ParallelRunner.MostWorkers];
    private readonly Av1SelfGuidedSearch[] _selfGuided = new Av1SelfGuidedSearch[Av1ParallelRunner.MostWorkers];
    private readonly Av1WienerSearch[] _wiener = new Av1WienerSearch[Av1ParallelRunner.MostWorkers];
    private readonly byte[][] _applyWindows = new byte[Av1ParallelRunner.MostWorkers][];
    private readonly int[][] _applyScratch = new int[Av1ParallelRunner.MostWorkers][];

    public Av1RestorationSearch()
    {
        for (var worker = 0; worker < Av1ParallelRunner.MostWorkers; worker++)
        {
            _windows[worker] = new Av1RestorationWindows();
            _selfGuided[worker] = new Av1SelfGuidedSearch();
            _wiener[worker] = new Av1WienerSearch();
            _applyWindows[worker] = [];
            _applyScratch[worker] = [];
        }
    }

    /// <summary>Whether the frame is searched for a restoration at all; without, no plane is restored.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    ///     The luma unit size: 64, 128 or 256. 128 by default, with chroma's halved: on the reference photographs at the
    ///     default quality it lowered error plus λ times bits more than 64, where the coefficients cost what the smaller
    ///     units gain, or 256, where one filter covers too much.
    /// </summary>
    public int LumaUnitSize { get; set; } = 128;

    /// <summary><c>lr_uv_shift</c>: the chroma units halved (1) or as large as luma's (0), in their own samples.</summary>
    public int ChromaShift { get; set; } = 1;

    /// <summary>The lr_type of <paramref name="plane" />.</summary>
    public int Type(int plane) => _types[plane];

    /// <summary>The unit size of <paramref name="plane" />, in its own samples.</summary>
    public int UnitSize(int plane) => _sizes[plane];

    /// <summary>The units across <paramref name="plane" />.</summary>
    public int UnitCols(int plane) => _cols[plane];

    /// <summary>The units down <paramref name="plane" />.</summary>
    public int UnitRows(int plane) => _rows[plane];

    /// <summary>Unit <paramref name="index" /> of <paramref name="plane" />, in raster order: its type, then its coefficients.</summary>
    public ReadOnlySpan<int> Unit(int plane, int index) => _units[plane].AsSpan(index * Values, Values);

    /// <summary>Whether a plane of the frame is restored.</summary>
    public bool Restores => _types[0] != FrameNone || _types[1] != FrameNone || _types[2] != FrameNone;

    /// <summary>Whether a chroma plane of the frame is restored.</summary>
    public bool RestoresChroma => _types[1] != FrameNone || _types[2] != FrameNone;

    /// <summary>
    ///     Chooses the restoration of <paramref name="frame" />, whose reconstruction CDEF has filtered and
    ///     <paramref name="deblocked" /> holds as the loop filter left it, and restores the reconstruction with it.
    /// </summary>
    public void Run(Av1Frame frame, Av1Planes deblocked)
    {
        _types.AsSpan().Clear();
        if (!Enabled)
            return;
        var recon = frame.Recon;
        var planes = recon.Monochrome ? 1 : 3;
        _cdef.Rent(recon.Width, recon.Height, recon.Monochrome);
        _cdef.CopyFrom(recon);
        for (var plane = 0; plane < planes; plane++)
        {
            var view = View(frame, deblocked, plane);
            _sizes[plane] = plane == 0 ? LumaUnitSize : LumaUnitSize >> ChromaShift;
            _cols[plane] = Av1RestorationPlane.Units(_sizes[plane], view.Restoration.Width);
            _rows[plane] = Av1RestorationPlane.Units(_sizes[plane], view.Restoration.Height);
            if (plane == 0)
                Reserve(view.Restoration, _sizes[0]);
            Search(view, plane, frame.Lambda);
        }

        for (var plane = 0; plane < planes; plane++)
        {
            if (_types[plane] != FrameNone)
                Apply(View(frame, deblocked, plane), plane);
        }
    }

    /// <summary>Gives back to the pool what the last frame took.</summary>
    public void Release()
    {
        for (var plane = 0; plane < 3; plane++)
        {
            if (_units[plane].Length > 0)
                ArrayPool<int>.Shared.Return(_units[plane]);
            _units[plane] = [];
        }

        ReleaseCandidates();
        _cdef.Release();
        for (var worker = 0; worker < Av1ParallelRunner.MostWorkers; worker++)
        {
            _windows[worker].Release();
            _selfGuided[worker].Release();
            _wiener[worker].Release();
            if (_applyWindows[worker].Length > 0)
                ArrayPool<byte>.Shared.Return(_applyWindows[worker]);
            if (_applyScratch[worker].Length > 0)
                ArrayPool<int>.Shared.Return(_applyScratch[worker]);
            _applyWindows[worker] = [];
            _applyScratch[worker] = [];
        }
    }

    // One plane: the frame as CDEF left it with the deblocked frame for the stripes' context, the source, and where
    // the restored samples go.
    private readonly record struct PlaneView(Av1RestorationPlane Restoration, byte[] Source, byte[] Recon, int Stride);

    private PlaneView View(Av1Frame frame, Av1Planes deblocked, int plane)
    {
        var recon = frame.Recon;
        var source = frame.Source;
        if (plane == 0)
        {
            return new PlaneView(new Av1RestorationPlane(_cdef.Y, deblocked.Y, recon.LumaWidth, recon.Width, recon.Height, 0),
                source.Y, recon.Y, recon.LumaWidth);
        }

        var width = (recon.Width + 1) >> 1;
        var height = (recon.Height + 1) >> 1;
        var stride = recon.ChromaWidth;
        return plane == 1
            ? new PlaneView(new Av1RestorationPlane(_cdef.U, deblocked.U, stride, width, height, 1), source.U, recon.U, stride)
            : new PlaneView(new Av1RestorationPlane(_cdef.V, deblocked.V, stride, width, height, 1), source.V, recon.V, stride);
    }

    // Every worker's buffers, for the largest unit of luma, whose units are the largest: taken here, on this thread, where
    // Release gives them back. A worker that grew them for a wider unit would give the smaller ones back on its own thread,
    // where the pool keeps them for that thread alone, and the next frame's worker on another thread would allocate again.
    private void Reserve(Av1RestorationPlane luma, int size)
    {
        // The last unit of a row or column takes what is left past the others, up to half a unit more, and a unit starts
        // 8 rows above its nominal place (Av1RestorationPlane.UnitRows).
        var widest = Math.Min(size * 3 / 2, luma.Width);
        var tallest = Math.Min((size * 3 / 2) + 8, luma.Height);
        for (var worker = 0; worker < Av1ParallelRunner.Workers; worker++)
        {
            _windows[worker].Reserve(widest, tallest);
            _selfGuided[worker].Reserve(widest);
            _wiener[worker].Reserve(widest);
        }
    }

    // Every unit restored with its choice, from the frame as CDEF left it into the reconstruction: each unit writes its
    // own samples and reads only the copy CDEF left, so the units are restored at the same time.
    private void Apply(PlaneView view, int plane)
    {
        var widest = Math.Min(_sizes[plane] * 3 / 2, view.Restoration.Width);
        var stripe = Av1RestorationPlane.StripeRows;
        var window = (widest + (2 * Av1RestorationPlane.Border)) * (stripe + (2 * Av1RestorationPlane.Border));
        var scratch = Math.Max(Av1WienerFilter.ScratchLength(widest, stripe), Av1SelfGuidedFilter.ScratchLength(widest, stripe));
        for (var worker = 0; worker < Av1ParallelRunner.Workers; worker++)
        {
            if (_applyWindows[worker].Length < window)
            {
                if (_applyWindows[worker].Length > 0)
                    ArrayPool<byte>.Shared.Return(_applyWindows[worker]);
                _applyWindows[worker] = ArrayPool<byte>.Shared.Rent(window);
            }

            if (_applyScratch[worker].Length < scratch)
            {
                if (_applyScratch[worker].Length > 0)
                    ArrayPool<int>.Shared.Return(_applyScratch[worker]);
                _applyScratch[worker] = ArrayPool<int>.Shared.Rent(scratch);
            }
        }

        RunUnits(PhaseApply, view, plane);
    }
}
