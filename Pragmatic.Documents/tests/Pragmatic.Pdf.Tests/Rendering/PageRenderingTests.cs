using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Pdf.Objects;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Rendering.RenderFiles;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     A page drawn to pixels: paths filled and stroked where the content puts them, clips, the graphics state saved and
///     restored, device colours, transparency from an ExtGState, and the page's size, crop and rotation. Each test reads
///     pixels well inside or well outside what it draws, so it checks where things go, not how an edge is smoothed.
/// </summary>
public class PageRenderingTests
{
    [Fact]
    public void A_filled_rectangle_lands_where_the_content_puts_it_on_a_white_page()
    {
        using var image = Render(Page("1 0 0 rg 20 10 60 30 re f"));

        Assert.Equal((200, 100), (image.Width, image.Height));
        AssertPixel(image, 50, 75, 255, 0, 0);
        AssertWhite(image, 10, 75);
        AssertWhite(image, 50, 50);
        AssertWhite(image, 90, 75);
    }

    [Fact]
    public void The_resolution_or_a_pixel_size_scales_the_page()
    {
        var pdf = Page("1 0 0 rg 20 10 60 30 re f");

        using (var doubled = Render(pdf, new PdfPageRenderOptions { Dpi = 144 }))
        {
            Assert.Equal((400, 200), (doubled.Width, doubled.Height));
            AssertPixel(doubled, 100, 150, 255, 0, 0);
        }

        using (var narrow = Render(pdf, new PdfPageRenderOptions { Width = 100 }))
            Assert.Equal((100, 50), (narrow.Width, narrow.Height));
        using (var boxed = Render(pdf, new PdfPageRenderOptions { Width = 400, Height = 100 }))
            Assert.Equal((200, 100), (boxed.Width, boxed.Height)); // fits within both, the page's proportions kept
    }

    [Fact]
    public void A_stroke_has_the_width_cap_and_dashes_the_state_gives_it()
    {
        using (var butt = Render(Page("0 0 1 RG 10 w 20 50 m 180 50 l S")))
        {
            AssertPixel(butt, 100, 50, 0, 0, 255);
            AssertWhite(butt, 100, 58);
            AssertWhite(butt, 100, 42);
            AssertWhite(butt, 17, 50);
        }

        using (var square = Render(Page("0 0 1 RG 10 w 2 J 20 50 m 180 50 l S")))
            AssertPixel(square, 17, 50, 0, 0, 255);

        using var dashed = Render(Page("[10 10] 0 d 4 w 0 G 0 50 m 200 50 l S"));
        AssertPixel(dashed, 5, 50, 0, 0, 0);
        AssertWhite(dashed, 15, 50);
        AssertPixel(dashed, 25, 50, 0, 0, 0);
    }

    [Fact]
    public void A_line_of_width_zero_is_the_thinnest_line_the_device_draws()
    {
        using var image = Render(Page("0 w 0 G 20 50.5 m 180 50.5 l S"));

        AssertPixel(image, 100, 49, 0, 0, 0);
        AssertWhite(image, 100, 47);
        AssertWhite(image, 100, 51);
    }

    [Fact]
    public void The_current_transformation_matrix_moves_and_scales_what_follows()
    {
        using var image = Render(Page("q 1 0 0 1 100 0 cm 0 g 0 0 10 10 re f Q q 2 0 0 2 0 0 cm 0 0 1 rg 0 0 10 10 re f Q"));

        AssertPixel(image, 105, 95, 0, 0, 0);
        AssertPixel(image, 15, 85, 0, 0, 255);
        AssertWhite(image, 25, 85);
    }

    [Fact]
    public void A_clip_bounds_what_is_painted_after_it_under_its_rule()
    {
        using (var image = Render(Page("20 20 40 40 re W n 1 0 0 rg 0 0 200 100 re f")))
        {
            AssertPixel(image, 40, 60, 255, 0, 0);
            AssertWhite(image, 100, 50);
            AssertWhite(image, 10, 60);
        }

        using var evenOdd = Render(Page("10 10 100 80 re 40 40 20 20 re W* n 1 0 0 rg 0 0 200 100 re f"));
        AssertWhite(evenOdd, 50, 50);
        AssertPixel(evenOdd, 20, 50, 255, 0, 0);
    }

    [Fact]
    public void Restoring_the_state_gives_back_the_colour_and_the_clip_saved()
    {
        using var image = Render(Page("q 1 0 0 rg 0 0 50 50 re W n 0 0 200 100 re f Q 150 0 50 100 re f"));

        AssertPixel(image, 25, 75, 255, 0, 0);
        AssertWhite(image, 100, 75);
        AssertPixel(image, 175, 50, 0, 0, 0); // the default fill colour, black, back with the state
    }

    [Fact]
    public void Device_colours_are_taken_in_each_of_their_spaces()
    {
        using var image = Render(Page(
            "0.5 g 0 0 40 100 re f 0 1 1 0 k 40 0 40 100 re f /DeviceRGB cs 0 1 0 sc 80 0 40 100 re f /DeviceGray CS 0 G 0.5 0 0 RG 10 w 120 50 m 160 50 l S"));

        AssertPixel(image, 20, 50, 128, 128, 128);
        AssertPixel(image, 60, 50, 255, 0, 0);
        AssertPixel(image, 100, 50, 0, 255, 0);
        AssertPixel(image, 140, 50, 128, 0, 0);
    }

    [Fact]
    public void An_icc_based_space_is_drawn_through_the_device_space_of_its_component_count()
    {
        var pdf = Page("/CS0 cs 0.2 sc 0 0 100 100 re f /CS1 cs 0 0 1 sc 100 0 100 100 re f", file =>
        {
            var gray = file.WriteStream(new PdfDictionary().Set("N", 1), new byte[16]);
            var rgb = file.WriteStream(new PdfDictionary().Set("N", 3), new byte[16]);
            return new PdfDictionary().Set("ColorSpace", new PdfDictionary()
                .Set("CS0", new PdfArray().Add(PdfNames.Of("ICCBased")).Add(gray))
                .Set("CS1", new PdfArray().Add(PdfNames.Of("ICCBased")).Add(rgb)));
        });

        using var image = Render(pdf);
        AssertPixel(image, 50, 50, 51, 51, 51);
        AssertPixel(image, 150, 50, 0, 0, 255);
    }

    [Fact]
    public void An_extended_graphics_state_sets_opacity_and_line_width()
    {
        var pdf = Page("/GS0 gs 1 0 0 rg 0 0 100 100 re f 0 G 100 50 m 200 50 l S", _ => new PdfDictionary().Set("ExtGState",
            new PdfDictionary().Set("GS0", new PdfDictionary().Set("Type", "ExtGState").Set("ca", 0.5).Set("CA", 1).Set("LW", 20))));

        using var image = Render(pdf);
        AssertPixel(image, 50, 50, 255, 128, 128);
        AssertPixel(image, 150, 58, 0, 0, 0);
        AssertWhite(image, 150, 30);
    }

    [Fact]
    public void The_crop_box_is_what_is_shown()
    {
        var pdf = Page("1 0 0 rg 60 0 20 100 re f", page: p => p.Set("CropBox", PdfArray.OfNumbers(50, 0, 200, 100)));

        using var image = Render(pdf);
        Assert.Equal((150, 100), (image.Width, image.Height));
        AssertPixel(image, 20, 50, 255, 0, 0);
        AssertWhite(image, 40, 50);
    }

    [Fact]
    public void A_user_unit_makes_each_unit_of_the_page_that_many_points()
    {
        // §14.11.2.1: UserUnit 3 makes the 200 x 100 box 600 x 300 points, drawn at 72 dpi as 600 x 300 pixels.
        var pdf = Page("1 0 0 rg 20 10 60 30 re f", page: p => p.Set("UserUnit", 3));

        using (var image = Render(pdf))
        {
            Assert.Equal((600, 300), (image.Width, image.Height));
            AssertPixel(image, 150, 225, 255, 0, 0);
            AssertWhite(image, 50, 225);
        }

        using var sized = Render(pdf, new PdfPageRenderOptions { Width = 300 });
        Assert.Equal((300, 150), (sized.Width, sized.Height));
        AssertPixel(sized, 75, 112, 255, 0, 0);
    }

    [Fact]
    public void A_rotated_page_is_drawn_turned_clockwise()
    {
        var pdf = Page("1 0 0 rg 0 0 50 50 re f", page: p => p.Set("Rotate", 90));

        using var image = Render(pdf);
        Assert.Equal((100, 200), (image.Width, image.Height));
        AssertPixel(image, 25, 25, 255, 0, 0); // the bottom-left corner, turned to the top-left
        AssertWhite(image, 75, 175);
        AssertWhite(image, 75, 25);
    }

    [Fact]
    public void A_page_as_png_holds_the_pixels_of_the_render()
    {
        var document = Open(Page("1 0 0 rg 20 10 60 30 re f"));

        using var pixels = Ok(document.RenderPage(1));
        using var png = PngDecoder.Decode(Ok(document.RenderPageToPng(1)));
        Assert.Equal((pixels.Width, pixels.Height), (png.Width, png.Height));
        Assert.Equal(pixels.Pixels.ToArray(), png.Pixels.ToArray());
    }

    [Fact]
    public void A_page_that_is_not_in_the_document_or_a_bad_option_is_refused()
    {
        var document = Open(Page("0 g 0 0 10 10 re f"));

        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderPage(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderPage(1, new PdfPageRenderOptions { Dpi = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.RenderPage(1, new PdfPageRenderOptions { Width = 0 }));
    }

    [Fact]
    public void A_render_larger_than_the_decoded_length_limit_is_refused_with_the_limit()
    {
        var refused = Open(Page("0 g 0 0 10 10 re f")).RenderPage(1, new PdfPageRenderOptions { Dpi = 100_000 });

        Assert.True(refused.IsFailure);
        Assert.Equal(PdfReadLimit.DecodedLength, refused.Error.Limit);
    }
}
