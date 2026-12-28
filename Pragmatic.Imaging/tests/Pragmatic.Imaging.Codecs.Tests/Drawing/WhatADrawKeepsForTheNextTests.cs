using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Imaging.Codecs.Tests.Fonts;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     A draw keeps what it works in, the edge list, the stroke's polylines and lists, the dash pattern, a gradient's ramp, the
///     lines of text, for the next draw on the same thread, so that a draw, once the thread has drawn before, allocates
///     nothing. What is kept must not carry anything into the next draw: a draw after a larger one paints what it paints on
///     its own.
/// </summary>
public class WhatADrawKeepsForTheNextTests
{
    private const int Size = 200;

    // The draws measured for each test, in the state the test sets up before each: see MeasuredDraw.Lowest.
    private const int Measured = 5;

    private static readonly VectorPath Ellipse = new VectorPath().AddEllipse(100, 100, 80, 60);
    private static readonly VectorPath Wave = new VectorPath().MoveTo(10, 150).CubicTo(60, 40, 140, 260, 190, 120);
    private static readonly Paint Ink = new Rgba(30, 40, 60);
    // A font of this class's own: the default one is shared by every test, and any of them can drop its masks (below).
    private static readonly TextStyle Body = new(Font.FromBytes(File.ReadAllBytes(FontFiles.Regular)), 18) { Kerning = false };
    private static readonly StrokeStyle Thick = new(9) { Join = LineJoin.Round, Cap = LineCap.Round };
    private static readonly StrokeStyle Dashed = new(5) { Cap = LineCap.Round, Dashes = [14, 7] };

    // Narrower than the ellipse, so pixels on either side fall before the first stop and past the last.
    private static readonly LinearGradient TwoStops = new(new Vector2(60, 0), new Vector2(140, 0),
        [new GradientStop(0, new Rgba(220, 40, 40)), new GradientStop(1, new Rgba(40, 80, 220))]);

    private static readonly Dictionary<string, Action<PixelBuffer>> Operations = new()
    {
        ["fill"] = image => ImageDrawing.Fill(image, Ellipse, Ink),
        ["stroke"] = image => ImageDrawing.Stroke(image, Wave, Ink, Thick),
        ["dashes"] = image => ImageDrawing.Stroke(image, Ellipse, Ink, Dashed),
        ["gradient"] = image => ImageDrawing.Fill(image, Ellipse, TwoStops),
        ["text"] = image => ImageDrawing.DrawText(image, "Sphinx of black quartz", 10, 60, Body, Ink),
    };

    public static TheoryData<string> Draws() => [.. Operations.Keys];

    [Theory]
    [MemberData(nameof(Draws))]
    public void A_draw_on_a_thread_that_has_drawn_before_allocates_nothing(string draw)
    {
        using var image = new PixelBuffer(Size, Size);
        var operation = Operations[draw];
        // The first draws take what is kept, and the runtime's own first-call work, such as a static constructor.
        var warmUp = MeasuredDraw.WarmUp(() => operation(image), 3);

        var measured = MeasuredDraw.Lowest(() => operation(image), Measured);

        measured.Allocated.Should().Be(0L, $"a draw keeps what it works in; {warmUp}; {measured.Context}");
    }

    // The packaged default font is one instance for the whole process, and its masks are dropped when any thread's text
    // takes it past its budget. Another test doing that between the warm-up and the measurement made the text draw draw
    // its glyphs again, and allocate: once on 2026-12-20 in a local gate, three times in the merge queue on 2026-12-26.
    [Fact]
    public void A_text_draw_allocates_nothing_when_another_thread_takes_the_default_font_past_its_budget()
    {
        using var image = new PixelBuffer(Size, Size);
        var operation = Operations["text"];
        var warmUp = MeasuredDraw.WarmUp(() => operation(image), 3);

        // A thread of its own and not an awaited task: the draw measured below must run on the thread that warmed it up. Before
        // each draw measured: the one before drew its glyphs again, if it had to, and they are in the font's masks once more.
        var measured = MeasuredDraw.Lowest(() => operation(image), Measured, () =>
        {
            var other = new Thread(FillTheDefaultFontPastItsBudget);
            other.Start();
            other.Join();
        });

        measured.Allocated.Should().Be(0L, $"a draw keeps what it works in; {warmUp}; {measured.Context}");
    }

    [Fact]
    public void A_clip_kept_and_reset_for_each_draw_allocates_nothing()
    {
        using var image = new PixelBuffer(Size, Size);
        using var clip = ClipMask.FromPath(Size, Size, new VectorPath());
        var star = new VectorPath().MoveTo(100, 10).LineTo(130, 190).LineTo(10, 70).LineTo(190, 70).LineTo(70, 190).Close();
        void Operation()
        {
            clip.Reset(Ellipse).Intersect(star);
            ImageDrawing.Fill(image, Wave, Ink, clip: clip);
        }

        var warmUp = MeasuredDraw.WarmUp(Operation, 3);

        var measured = MeasuredDraw.Lowest(Operation, Measured);

        measured.Allocated.Should().Be(0L, $"a draw keeps what it works in; {warmUp}; {measured.Context}");
    }

    // The shared array pool is not this thread's: another thread drawing at the same time takes from it, and a collection
    // under memory pressure trims it. Under the gate's load a draw found it empty and allocated 1248 bytes (#1182).
    [Theory]
    [MemberData(nameof(Draws))]
    public void A_draw_allocates_nothing_when_the_shared_pool_is_empty(string draw)
    {
        using var image = new PixelBuffer(Size, Size);
        var operation = Operations[draw];
        var warmUp = MeasuredDraw.WarmUp(() => operation(image), 3);

        // Emptied again before each draw measured: the one before gave back what it took.
        using var drained = new DrainedSharedPool();
        var measured = MeasuredDraw.Lowest(() => operation(image), Measured, drained.Again);

        measured.Allocated.Should().Be(0L, $"a draw keeps what it works in; {warmUp}; {measured.Context}");
    }

    [Fact]
    public void A_kept_clip_allocates_nothing_when_the_shared_pool_is_empty()
    {
        using var image = new PixelBuffer(Size, Size);
        using var clip = ClipMask.FromPath(Size, Size, new VectorPath());
        var star = new VectorPath().MoveTo(100, 10).LineTo(130, 190).LineTo(10, 70).LineTo(190, 70).LineTo(70, 190).Close();
        void Operation()
        {
            clip.Reset(Ellipse).Intersect(star);
            ImageDrawing.Fill(image, Wave, Ink, clip: clip);
        }

        var warmUp = MeasuredDraw.WarmUp(Operation, 3);

        using var drained = new DrainedSharedPool();
        var measured = MeasuredDraw.Lowest(Operation, Measured, drained.Again);

        measured.Allocated.Should().Be(0L, $"a draw keeps what it works in; {warmUp}; {measured.Context}");
    }

    [Fact]
    public void A_draw_after_a_larger_one_paints_what_it_paints_on_its_own()
    {
        using var alone = new PixelBuffer(Size, Size);
        Draw(alone);

        // A gradient with more stops, a dash pattern with more lengths, a path with more points and a clip, all on the
        // thread first: the ramp, the pattern, the lists and the edge list each grow past what the draw below needs.
        using var larger = new PixelBuffer(Size * 2, Size * 2);
        GradientStop[] five = [.. Enumerable.Range(0, 5).Select(k => new GradientStop(k / 4f, new Rgba((byte)(k * 60), 200, 90)))];
        var many = new VectorPath().AddEllipse(200, 200, 190, 170).AddEllipse(200, 200, 90, 60);
        using var clip = ClipMask.FromPath(Size * 2, Size * 2, many);
        ImageDrawing.Fill(larger, many, new RadialGradient(new Vector2(200, 200), 190, five, SpreadMethod.Reflect), clip: clip);
        ImageDrawing.Stroke(larger, many, Ink, new StrokeStyle(3) { Dashes = [4, 2, 9, 3, 1, 5] });
        ImageDrawing.DrawText(larger, "A longer line of text\nand a second one", 10, 60, Body, Ink);

        using var after = new PixelBuffer(Size, Size);
        Draw(after);

        after.Pixels.ToArray().Should().Equal(alone.Pixels.ToArray());
        alone.Pixels.ToArray().Count(value => value != 0).Should().BeGreaterThan(Size * Size, "the draws paint");
    }

    [Fact]
    public void An_edge_list_taken_after_one_that_reached_lower_ends_at_its_own_lines()
    {
        // A bottom left over would not change a pixel, only send the rasterizer down rows that hold nothing.
        using (var deep = EdgeList.Rent(Size, Size))
            deep.Add(new Vector2(10, 5), new Vector2(20, 190));

        using var shallow = EdgeList.Rent(Size, Size);
        shallow.Add(new Vector2(10, 5), new Vector2(20, 40));

        shallow.Bottom.Should().Be(40f);
    }

    private static void FillTheDefaultFontPastItsBudget()
    {
        using var scratch = new PixelBuffer(Size * 2, Size);
        for (var size = 120; size <= 256; size += 4)
            for (var quarter = 0; quarter < 4; quarter++)
                ImageDrawing.DrawText(scratch, "Sphinx of black quartz", 5 + quarter / 4f, 150, new TextStyle(Font.Default, size), Ink);
    }

    private static void Draw(PixelBuffer image)
    {
        // A buffer's memory comes from a pool and is not cleared.
        image.Pixels.Clear();
        foreach (var operation in Operations.Values)
            operation(image);
    }
}
