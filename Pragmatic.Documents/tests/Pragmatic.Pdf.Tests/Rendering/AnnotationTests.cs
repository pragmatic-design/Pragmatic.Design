using System.Text;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;
using Xunit.Abstractions;
using static Pragmatic.Pdf.Tests.Editing.EditFiles;
using static Pragmatic.Pdf.Tests.Rendering.RenderFiles;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     Annotations drawn from their normal appearances (ISO 32000-1 §12.5.5) when the options ask: the appearance's box,
///     through its matrix, fitted to the annotation's rectangle; the state <c>/AS</c> names; and the annotations a viewer
///     does not show (hidden, not for view, pop-ups, optional content off) left out. Pages PDFium draws the same way are
///     held to it; widgets and optional content, which PDFium's page rendering does not handle as the standard says, are
///     checked by pixel.
/// </summary>
public class AnnotationTests(ITestOutputHelper output)
{
    private const double MeanLimit = 0.5;
    private const double TileLimit = 3;

    // A red square with a blue bar across its top, so a flip or a turn shows: 0..10 in its own space.
    private const string Square = "1 0 0 rg 0 0 10 10 re f 0 0 1 rg 0 8 10 2 re f";

    [Fact]
    public void An_appearance_is_fitted_to_the_rectangle_through_its_matrix()
    {
        var pdf = Annotated(file => new PdfArray()
            .Add(Annotation("Square", [20, 20, 80, 80], Form(file, Square, [0, 0, 10, 10])))
            .Add(Annotation("Square", [110, 30, 190, 70], Form(file, Square, [0, 0, 10, 10], [0, 1, -1, 0, 0, 0]))));

        PdfiumColours.AssertLikePdfium(pdf, "annotation-fitted", output, MeanLimit, TileLimit, annotations: true);
        using var image = Render(pdf, new PdfPageRenderOptions { Annotations = true });
        AssertPixel(image, 50, 60, 255, 0, 0);
        AssertPixel(image, 50, 25, 0, 0, 255); // the bar at the top of the rectangle
        AssertPixel(image, 115, 50, 0, 0, 255); // turned a quarter: the bar on the left
    }

    [Fact]
    public void Annotations_are_not_drawn_unless_asked()
    {
        var pdf = Annotated(file => new PdfArray().Add(Annotation("Square", [20, 20, 80, 80], Form(file, Square, [0, 0, 10, 10]))));

        using var image = Render(pdf);

        AssertWhite(image, 50, 50);
        AssertPixel(image, 50, 90, 204, 204, 204); // the page's own content
    }

    [Fact]
    public void The_state_the_annotation_is_in_chooses_its_appearance()
    {
        var pdf = Annotated(file =>
        {
            var states = new PdfDictionary().Set("On", Form(file, "0 0.6 0 rg 0 0 10 10 re f", [0, 0, 10, 10]))
                .Set("Off", Form(file, "0.5 0 0.5 rg 0 0 10 10 re f", [0, 0, 10, 10]));
            return new PdfArray().Add(Annotation("Square", [20, 20, 80, 80], states).Set("AS", "Off"))
                .Add(Annotation("Square", [110, 20, 170, 80], states).Set("AS", "On"))
                .Add(Annotation("Square", [180, 20, 195, 80], states).Set("AS", "Unknown"));
        });

        PdfiumColours.AssertLikePdfium(pdf, "annotation-states", output, MeanLimit, TileLimit, annotations: true);
        using var image = Render(pdf, new PdfPageRenderOptions { Annotations = true });
        AssertPixel(image, 50, 50, 128, 0, 128);
        AssertPixel(image, 140, 50, 0, 153, 0);
        AssertWhite(image, 187, 50);
    }

    [Fact]
    public void Hidden_annotations_those_not_for_view_and_pop_ups_are_left_out()
    {
        var pdf = Annotated(file => new PdfArray()
            .Add(Annotation("Square", [10, 20, 50, 80], Form(file, Square, [0, 0, 10, 10]), flags: 2))
            .Add(Annotation("Square", [60, 20, 100, 80], Form(file, Square, [0, 0, 10, 10]), flags: 32))
            .Add(Annotation("Popup", [110, 20, 150, 80], Form(file, Square, [0, 0, 10, 10])))
            .Add(Annotation("Widget", [160, 20, 190, 80], Form(file, Square, [0, 0, 10, 10]), flags: 4)));

        using var image = Render(pdf, new PdfPageRenderOptions { Annotations = true });

        AssertWhite(image, 30, 50);
        AssertWhite(image, 80, 50);
        AssertWhite(image, 130, 50);
        // A form field's widget is drawn like any other annotation. PDFium draws widgets only through its form-filling
        // environment, which the reference does not start, so this one is checked by pixel.
        AssertPixel(image, 175, 60, 255, 0, 0);
    }

    [Fact]
    public void An_annotation_in_a_group_that_is_off_is_left_out()
    {
        PdfIndirect? off = null;
        var pdf = Annotated(file =>
        {
            off = new PdfIndirect(file.Write(new PdfDictionary().Set("Type", "OCG").Set("Name", new PdfString("Off"u8.ToArray()))));
            return new PdfArray()
                .Add(Annotation("Square", [20, 20, 80, 80], Form(file, Square, [0, 0, 10, 10])).Set("OC", off))
                .Add(Annotation("Square", [100, 20, 140, 80], Form(file, Square, [0, 0, 10, 10], oc: off)))
                .Add(Annotation("Square", [150, 20, 190, 80], Form(file, Square, [0, 0, 10, 10])));
        }, catalog => catalog.Set("OCProperties", new PdfDictionary().Set("OCGs", new PdfArray().Add(off!))
            .Set("D", new PdfDictionary().Set("OFF", new PdfArray().Add(off!)))));

        // §12.5.2 makes an annotation's /OC decide whether it is shown; PDFium draws it regardless, so this is checked by pixel.
        using var image = Render(pdf, new PdfPageRenderOptions { Annotations = true });
        AssertWhite(image, 50, 50);
        AssertWhite(image, 120, 60);
        AssertPixel(image, 170, 60, 255, 0, 0);
    }

    [Fact]
    public void A_field_filled_here_is_drawn_as_flattening_it_draws_it()
    {
        var box = new PdfRectangle(72, 600, 300, 640);
        var document = Open(Sheets(1));
        var added = document.AddFields([new PdfFieldDefinition { Name = "city", Type = PdfFieldType.Text, Page = 1, Bounds = box, Value = "Turin" }]);
        Assert.True(added.IsSuccess);

        using var bare = Ok(document.RenderPage(1));
        using var drawn = Ok(document.RenderPage(1, new PdfPageRenderOptions { Annotations = true }));
        Ok(document.FlattenFields());
        using var flattened = Ok(document.RenderPage(1));

        var top = (int)(bare.Height - box.Top);
        Assert.Equal(0, Inked(bare, (int)box.Left, top, (int)box.Width, (int)box.Height));
        Assert.True(Inked(drawn, (int)box.Left, top, (int)box.Width, (int)box.Height) > 20, "the field's value is not drawn");
        TextFiles.AssertSameImage(flattened, drawn, tolerance: 1);
    }

    // The pixels of the area darker than mid grey.
    private static int Inked(PixelBuffer image, int left, int top, int width, int height)
    {
        var count = 0;
        for (var y = top; y < top + height; y++)
            for (var x = left; x < left + width; x++)
                count += image.Row(y)[x * 4 + 1] < 128 ? 1 : 0;
        return count;
    }

    // A page with a grey band along its bottom, and the annotations the callback writes.
    private static byte[] Annotated(Func<PdfFileWriter, PdfArray> annotations, Action<PdfDictionary>? catalog = null)
    {
        PdfArray? list = null;
        return Page("0.8 g 0 0 200 15 re f", file =>
        {
            list = annotations(file);
            return new PdfDictionary();
        }, page => page.Set("Annots", list!), catalog: catalog);
    }

    // A form XObject for an appearance; with oc, its own optional content group.
    private static PdfIndirect Form(PdfFileWriter file, string content, double[] box, double[]? matrix = null, PdfObject? oc = null)
    {
        var dictionary = new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Form").Set("BBox", PdfArray.OfNumbers(box));
        if (matrix is not null)
            dictionary.Set("Matrix", PdfArray.OfNumbers(matrix));
        if (oc is not null)
            dictionary.Set("OC", oc);
        return new PdfIndirect(file.WriteStream(dictionary, Encoding.Latin1.GetBytes(content)));
    }

    private static PdfDictionary Annotation(string subtype, double[] rect, PdfObject normal, int flags = 0)
    {
        var annotation = new PdfDictionary().Set("Type", "Annot").Set("Subtype", subtype).Set("Rect", PdfArray.OfNumbers(rect))
            .Set("AP", new PdfDictionary().Set("N", normal));
        if (flags != 0)
            annotation.Set("F", flags);
        return annotation;
    }
}
