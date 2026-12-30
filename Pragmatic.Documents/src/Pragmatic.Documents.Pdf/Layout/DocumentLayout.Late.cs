using System.Globalization;
using Pragmatic.Documents.Model;
using Pragmatic.Pdf.Archive;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;
using Pragmatic.Pdf.Graphics;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>What is painted once the page count is known: headers, footers, and the fields whose room was reserved in the body.</summary>
internal sealed partial class DocumentLayout
{
    /// <summary>A page whose header, footer and late fields wait for the page count: what to paint and where, at the end.</summary>
    private sealed record LatePage(PdfReference Content, PdfReference Page, PageGeometry Geometry, IReadOnlyList<DocumentNode>? Header, IReadOnlyList<DocumentNode>? Footer, List<(LateField Field, double Left, double Right, double Baseline, TextStyle Style, string Tag, int Mcid)> Fields);

    private readonly List<LatePage> _latePages = [];

    /// <summary>The widest value a late field is given room for: four digits.</summary>
    private const string LateFieldRoom = "9999";

    /// <summary>Paints every page's header, footer and late fields, now that every page number is known, into the streams the pages reference.</summary>
    private void FinishLatePages()
    {
        using var content = new ContentStreamBuilder();
        var items = _pool.RentItems();
        foreach (var late in _latePages)
        {
            content.Reset();
            EmbeddedFont? font = null;
            var size = -1.0;
            Rgb? fill = null;
            var pageNumber = _document.PageNumberOf(late.Page);
            var fields = new FieldContext(pageNumber, _pageCount);

            foreach (var (field, left, right, baseline, style, tag, mcid) in late.Fields)
            {
                var value = field.Kind switch
                {
                    LateFieldKind.Page => pageNumber,
                    LateFieldKind.PageCount => _pageCount,
                    _ => field.HeadingIndex < _outline.Count ? _document.PageNumberOf(_outline[field.HeadingIndex].Page) : 0,
                };
                items.Clear();
                _shaper.Shape(value.ToString(_options.Culture ?? CultureInfo.InvariantCulture), style, items);
                var line = _pool.RentLine();
                var width = 0.0;
                foreach (var item in items)
                {
                    line.Items.Add(item);
                    line.Offsets.Add(width);
                    width += item.Width;
                }

                line.Width = width;
                // The value is content of the element its room was reserved in, under the MCID reserved with it; or an artifact,
                // when its room was in one.
                if (mcid < 0)
                    content.BeginArtifact();
                else
                    content.BeginMarkedContent(tag, mcid);
                PageComposer.DrawLine(content, line, field.AlignLeft ? left : right - width, late.Geometry.Height - baseline, late.Geometry.Height, ref font, ref size, ref fill);
                content.EndMarkedContent();
                _pool.Return([line]);
            }

            if (late.Header is { Count: > 0 } header)
            {
                // Header: its lines sit in the top margin, ending a third of the margin above the content.
                var blocks = RunningBlocks(header, late.Geometry.ContentWidth, fields);
                var y = Math.Max(0, late.Geometry.Top * 2 / 3 - RunningHeight(blocks));
                // The running header and footer repeat on every page: artifacts of pagination, not content.
                content.BeginArtifact("Header");
                DrawRunning(content, blocks, late.Geometry, ref y, ref font, ref size, ref fill);
                content.EndMarkedContent();
            }

            if (late.Footer is { Count: > 0 } footer)
            {
                var blocks = RunningBlocks(footer, late.Geometry.ContentWidth, fields);
                var y = late.Geometry.ContentBottom + late.Geometry.Bottom / 3;
                content.BeginArtifact("Footer");
                DrawRunning(content, blocks, late.Geometry, ref y, ref font, ref size, ref fill);
                content.EndMarkedContent();
            }

            _document.File.WriteStream(late.Content, new PdfDictionary(), content.Written, _options.Compression);
        }

        _pool.Return(items);
    }

    /// <summary>
    ///     A header's or footer's nodes, each a block of its own with its own alignment, as the body lays them
    ///     out: a right-aligned header ends at the right margin. Rented: <see cref="DrawRunning" /> returns them.
    /// </summary>
    private List<List<Line>> RunningBlocks(IReadOnlyList<DocumentNode> nodes, double width, FieldContext fields)
    {
        var blocks = new List<List<Line>>(nodes.Count);
        for (var i = 0; i < nodes.Count; i++)
            blocks.Add(ParagraphLines([nodes[i]], TextStyle.Default, width, fields, nodes[i].Style?.TextAlign ?? TextAlign.Left));
        return blocks;
    }

    private static double RunningHeight(List<List<Line>> blocks)
    {
        var height = 0.0;
        for (var i = 0; i < blocks.Count; i++)
            height += ParagraphHeight(blocks[i], TextStyle.Default) + (i > 0 ? RunningGap : 0);
        return height;
    }

    /// <summary>The space between two blocks of a header or footer: the body's paragraph spacing.</summary>
    private static double RunningGap => TextStyle.Default.FontSize * LayoutDefaults.ParagraphSpacing;

    private void DrawRunning(ContentStreamBuilder content, List<List<Line>> blocks, PageGeometry geometry, ref double y, ref EmbeddedFont? font, ref double size, ref Rgb? fill)
    {
        for (var i = 0; i < blocks.Count; i++)
        {
            if (i > 0)
                y += RunningGap;
            DrawLines(content, blocks[i], TextStyle.Default, geometry.Left, ref y, geometry.Height, ref font, ref size, ref fill);
            _pool.Return(blocks[i]);
        }
    }

    private static void DrawLines(ContentStreamBuilder content, List<Line> lines, TextStyle style, double x, ref double y, double pageHeight, ref EmbeddedFont? font, ref double size, ref Rgb? fill)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            if (i > 0)
                y += style.GapBefore(lines[i].Ascent);
            y += lines[i].Ascent;
            PageComposer.DrawLine(content, lines[i], x, y, pageHeight, ref font, ref size, ref fill);
        }
    }

    private string FieldText(FieldNode field, FieldContext fields)
    {
        var culture = _options.Culture ?? CultureInfo.InvariantCulture;
        var now = _options.Now ?? DateTimeOffset.Now;
        return field.FieldType switch
        {
            FieldType.Page => fields.Page.ToString(culture),
            FieldType.NumPages => (fields.NumPages ?? 0).ToString(culture),
            FieldType.Date => now.ToString(field.Format ?? "d", culture),
            FieldType.Time => now.ToString(field.Format ?? "t", culture),
            FieldType.FileName => _fileName,
            _ => throw new PdfRenderException($"Unknown field type {field.FieldType}."),
        };
    }

    /// <summary>The page the body is on: known while laying it out; the total is not.</summary>
    private FieldContext Fields => new(_page!.PageNumber, null);
}
