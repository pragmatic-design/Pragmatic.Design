using System.Numerics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Drawing;

/// <summary>
///     What every scene draws, built once for both libraries from the same calls, so a benchmark times the drawing and not
///     the building of its paths. The fonts are the Noto Sans that <see cref="Font.Default" /> embeds, given to Skia as bytes.
/// </summary>
internal sealed class SceneSet : IDisposable
{
    public const int Size = 512;

    public static readonly string[] Lines =
    [
        "Hamburgefonstiv ÄÖÜ àé 0123456789",
        "The quick brown fox jumps over the lazy dog.",
        "Sphinx of black quartz, judge my vow; Wy Av To.",
        "Pack my box with five dozen liquor jugs!",
    ];

    public const string Heading = "Pragmatic.Imaging";

    public SceneSet()
    {
        Shapes =
        [
            (new ScenePath().Star(140, 140, 5, 110, 45).Finish(), new Rgba(220, 60, 50)),
            (new ScenePath().Ellipse(370, 130, 110, 70).Finish(), new Rgba(40, 120, 200)),
            (new ScenePath().Ellipse(140, 380, 100, 100).Ellipse(140, 380, 55, 55).Finish(FillRule.EvenOdd), new Rgba(30, 160, 90)),
            (new ScenePath().MoveTo(290, 300).CubicTo(340, 230, 460, 250, 470, 330).ArcTo(70, 50, 0, false, true, 330, 450)
                .CubicTo(300, 430, 260, 360, 290, 300).Close().Finish(), new Rgba(240, 170, 30, 200)),
        ];

        LineJoin[] joins = [LineJoin.Miter, LineJoin.Round, LineJoin.Bevel];
        LineCap[] caps = [LineCap.Butt, LineCap.Round, LineCap.Square];
        var strokes = new List<(ScenePath, StrokeStyle)>();
        for (var row = 0; row < joins.Length; row++)
        {
            for (var column = 0; column < caps.Length; column++)
            {
                var (x, y) = (24f + column * 165, 28f + row * 165);
                var path = new ScenePath().MoveTo(x, y + 110).LineTo(x + 40, y).LineTo(x + 80, y + 110).LineTo(x + 130, y + 30).Finish();
                strokes.Add((path, new StrokeStyle(14) { Join = joins[row], Cap = caps[column] }));
            }
        }

        Strokes = strokes;

        Dashes =
        [
            (new ScenePath().Ellipse(256, 256, 200, 150).Finish(), new StrokeStyle(8) { Cap = LineCap.Round, Dashes = [24, 12] }),
            (new ScenePath().MoveTo(40, 470).CubicTo(160, 330, 340, 600, 470, 440).Finish(), new StrokeStyle(4) { Dashes = [6, 6] }),
        ];

        ClipOuter = new ScenePath().Ellipse(256, 256, 220, 160).Finish();
        ClipInner = new ScenePath().Star(256, 256, 7, 250, 110).Finish();
        var stripes = new List<(ScenePath, Rgba)>();
        for (var i = 0; i < 16; i++)
            stripes.Add((new ScenePath().Rectangle(i * 32, 0, 32, Size).Finish(), new Rgba((byte)(i * 15), (byte)(200 - i * 10), (byte)(80 + i * 10))));
        ClipStripes = stripes;

        LinearPath = new ScenePath().Rectangle(32, 32, 448, 200).Finish();
        Linear = new LinearGradient(new Vector2(32, 0), new Vector2(480, 0),
            [new GradientStop(0, new Rgba(220, 40, 40)), new GradientStop(0.5f, new Rgba(250, 210, 40)), new GradientStop(1, new Rgba(40, 80, 220))]);
        RadialPath = new ScenePath().Ellipse(256, 370, 200, 120).Finish();
        Radial = new RadialGradient(new Vector2(256, 370), 200,
            [new GradientStop(0, new Rgba(255, 255, 255)), new GradientStop(1, new Rgba(20, 80, 160))]);

        RegularFont = Resource("Pragmatic.Imaging.Codecs.Fonts.NotoSans-Regular.ttf");
        BoldFont = Resource("Pragmatic.Imaging.Codecs.Fonts.NotoSans-Bold.ttf");
    }

    public IReadOnlyList<(ScenePath Path, Rgba Colour)> Shapes { get; }

    public IReadOnlyList<(ScenePath Path, StrokeStyle Style)> Strokes { get; }

    public IReadOnlyList<(ScenePath Path, StrokeStyle Style)> Dashes { get; }

    public ScenePath ClipOuter { get; }

    public ScenePath ClipInner { get; }

    public IReadOnlyList<(ScenePath Path, Rgba Colour)> ClipStripes { get; }

    public ScenePath LinearPath { get; }

    public LinearGradient Linear { get; }

    public ScenePath RadialPath { get; }

    public RadialGradient Radial { get; }

    public byte[] RegularFont { get; }

    public byte[] BoldFont { get; }

    public static Rgba Ink => new(30, 40, 60);

    public void Dispose()
    {
        foreach (var (path, _) in Shapes)
            path.Dispose();
        foreach (var (path, _) in Strokes)
            path.Dispose();
        foreach (var (path, _) in Dashes)
            path.Dispose();
        foreach (var (path, _) in ClipStripes)
            path.Dispose();
        ClipOuter.Dispose();
        ClipInner.Dispose();
        LinearPath.Dispose();
        RadialPath.Dispose();
    }

    private static byte[] Resource(string name)
    {
        using var stream = typeof(Font).Assembly.GetManifestResourceStream(name)
                           ?? throw new InvalidOperationException($"No resource {name} in {typeof(Font).Assembly.GetName().Name}.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
