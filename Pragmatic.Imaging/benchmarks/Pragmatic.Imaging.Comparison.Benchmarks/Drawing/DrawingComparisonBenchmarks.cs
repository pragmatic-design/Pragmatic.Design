using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Drawing;

/// <summary>
///     The rasterizer of #987 against SkiaSharp's on the same scenes (<see cref="DrawingScene" />), one call drawing a whole
///     scene on a canvas cleared to white. <see cref="DrawingVerification" /> holds each library's scene to the other's
///     before anything is timed.
/// </summary>
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByParams)]
public class DrawingComparisonBenchmarks
{
    private SceneSet _scenes = null!;
    private IDrawingCanvas _canvas = null!;

    public static IEnumerable<string> Libraries => DrawingVerification.Libraries;

    public static IEnumerable<DrawingScene> Scenes => Enum.GetValues<DrawingScene>();

    [ParamsSource(nameof(Scenes))]
    public DrawingScene Scene { get; set; }

    [ParamsSource(nameof(Libraries))]
    public string Library { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        _scenes = new SceneSet();
        _canvas = DrawingVerification.Create(Library, _scenes);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _canvas.Dispose();
        _scenes.Dispose();
    }

    [Benchmark]
    public void Draw() => _canvas.Draw(Scene);
}
