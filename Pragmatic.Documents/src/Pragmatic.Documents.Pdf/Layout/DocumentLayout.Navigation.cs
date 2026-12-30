using System.Globalization;
using Pragmatic.Documents.Model;
using Pragmatic.Pdf.Archive;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>Navigation: the headings and where they land, named destinations, the outline, the table of contents.</summary>
internal sealed partial class DocumentLayout
{
    private readonly Dictionary<string, (PdfReference Page, double Top)> _destinations = new(StringComparer.Ordinal);
    private readonly List<(int Level, string Title, PdfReference Page, double Top)> _outline = [];
    private readonly List<(int Level, string Title)> _headings = [];

    /// <summary>The name a heading's destination gets, for the table of contents to link to it.</summary>
    private static string HeadingDestination(int index) => "\u0001heading-" + index.ToString(CultureInfo.InvariantCulture);

    /// <summary>The block-level headings of a node list, in document order, as <see cref="Heading" /> will meet them.</summary>
    private void CollectHeadings(IReadOnlyList<DocumentNode> nodes)
    {
        foreach (var node in nodes)
        {
            switch (node)
            {
                case HeadingNode heading:
                    _headings.Add((Math.Clamp(heading.Level, 1, LayoutDefaults.HeadingSizes.Length), heading.Content));
                    break;
                case TocNode toc when toc.Title is { } title:
                    _headings.Add((1, title)); // the contents' own title is a heading, as today's engine renders it
                    break;
                case ContainerNode container:
                    CollectHeadings(container.Children);
                    break;
                case BookmarkNode bookmark:
                    CollectHeadings(bookmark.Children);
                    break;
            }
        }
    }

    /// <summary>A heading where the flow is: into the outline and, as a named destination, where the contents can link.</summary>
    private void RegisterHeading(int level, string title)
    {
        var (page, top) = Here;
        _destinations[HeadingDestination(_outline.Count)] = (page, top);
        _outline.Add((level, title, page, top));
    }

    /// <summary>The named destinations the bookmarks made, and the outline the headings made, into the catalog.</summary>
    private void FinishNavigation()
    {
        var file = _document.File;
        if (_destinations.Count > 0)
        {
            var dests = new PdfDictionary();
            foreach (var (name, (page, top)) in _destinations)
                dests.Set(name, new PdfArray().Add(page).Add(new PdfName("XYZ")).Add(PdfNull.Instance).Add(top).Add(PdfNull.Instance));
            _document.Catalog.Set("Dests", file.Write(dests));
        }

        if (_outline.Count > 0)
            _document.Catalog.Set("Outlines", WriteOutline());
    }

    /// <summary>The outline as a tree by heading level: an item is the child of the nearest preceding item of a lower level.</summary>
    private PdfReference WriteOutline()
    {
        var file = _document.File;
        var root = file.Allocate();
        var references = new PdfReference[_outline.Count];
        for (var i = 0; i < references.Length; i++)
            references[i] = file.Allocate();

        // For each item: its parent (or the root), previous and next siblings, first and last children, count.
        var parent = new int[_outline.Count];
        var stack = new Stack<int>();
        for (var i = 0; i < _outline.Count; i++)
        {
            while (stack.Count > 0 && _outline[stack.Peek()].Level >= _outline[i].Level)
                stack.Pop();
            parent[i] = stack.Count > 0 ? stack.Peek() : -1;
            stack.Push(i);
        }

        var dictionaries = new PdfDictionary[_outline.Count];
        for (var i = 0; i < _outline.Count; i++)
        {
            var (_, title, page, top) = _outline[i];
            dictionaries[i] = new PdfDictionary()
                .SetText("Title", title)
                .Set("Parent", parent[i] < 0 ? root : references[parent[i]])
                .Set("Dest", new PdfArray().Add(page).Add(new PdfName("XYZ")).Add(PdfNull.Instance).Add(top).Add(PdfNull.Instance));
        }

        var rootDictionary = new PdfDictionary().Set("Type", "Outlines");
        var lastChild = new Dictionary<int, int>(); // parent index (−1 for the root) → last child seen
        var childCount = new Dictionary<int, int>();
        for (var i = 0; i < _outline.Count; i++)
        {
            var p = parent[i];
            if (lastChild.TryGetValue(p, out var previous))
            {
                dictionaries[previous].Set("Next", references[i]);
                dictionaries[i].Set("Prev", references[previous]);
            }
            else
            {
                (p < 0 ? rootDictionary : dictionaries[p]).Set("First", references[i]);
            }

            (p < 0 ? rootDictionary : dictionaries[p]).Set("Last", references[i]);
            lastChild[p] = i;
            childCount[p] = childCount.GetValueOrDefault(p) + 1;
        }

        for (var i = 0; i < _outline.Count; i++)
        {
            if (childCount.TryGetValue(i, out var count))
                dictionaries[i].Set("Count", count); // open: a positive count shows the children
            file.Write(references[i], dictionaries[i]);
        }

        rootDictionary.Set("Count", childCount.GetValueOrDefault(-1));
        file.Write(root, rootDictionary);
        return root;
    }

    /// <summary>
    ///     The table of contents, in the flow where its node is, as Typst's outline: an optional title (a
    ///     level-1 heading), then one entry per heading up to the depth asked, indented by level, with dot
    ///     leaders and the heading's page number as a late field, each linked to its heading.
    /// </summary>
    private void TableOfContents(TocNode toc, TextStyle inherited)
    {
        var style = inherited.Apply(toc.Style);
        if (toc.Title is { } title)
            Heading(new HeadingNode { Content = title, Level = 1 }, inherited);

        var geometry = _page!.Geometry;
        var room = _shaper.ShapeLate(new LateField(LateFieldKind.Page), LateFieldRoom, style).Width;
        var gap = style.FontSize * 0.5;
        var dot = _shaper.ShapeWord(".", style, false);
        var dotPitch = Math.Max(dot.Width, style.FontSize * 0.4);

        // TOC, an item (TOCI) per entry (§14.8.4.3.2); written only when it has an entry, like any element.
        _tree.Open("TOC");
        for (var index = 0; index < _headings.Count; index++)
        {
            var (level, heading) = _headings[index];
            if (level > toc.MaxLevel)
                continue;

            var indent = style.FontSize * LayoutDefaults.ListIndent * (level - 1);
            var entryStyle = style with { Link = "#" + HeadingDestination(index) };
            var items = _pool.RentItems();
            _shaper.Shape(heading, entryStyle, items);
            var lines = _pool.RentLines();
            LineBreaker.Break(items, geometry.ContentWidth - indent - room - gap, 0, TextAlign.Left, _shaper, _pool, lines);
            _pool.Return(items);

            BeforeBlock(index == 0 || _spacingBelowPrevious is not null ? style.FontSize * LayoutDefaults.ParagraphSpacing : style.FontSize * LayoutDefaults.Leading);
            // Each entry is an item, its leader and page number with it: the entry's text, readable in order.
            _tree.Open("TOCI");
            for (var i = 0; i < lines.Count; i++)
            {
                var height = lines[i].Ascent + (i > 0 ? style.GapBefore(lines[i].Ascent) : 0);
                if (i == 0)
                    EnsureRoom(height);
                else if (_page!.Remaining < height && _page.Y > geometry.Top)
                    NewPage();
                _page!.Y += height;
                _page.DrawLine(lines[i], geometry.Left + indent, _page.Y);

                if (i == lines.Count - 1)
                {
                    // Dot leaders from the end of the title to the number's room, then the number itself.
                    var leader = _pool.RentLine();
                    var x = geometry.Left + indent + lines[i].Width + gap;
                    var end = geometry.Left + geometry.ContentWidth - room - gap;
                    var offset = 0.0;
                    for (var dx = x; dx + dot.Width <= end; dx += dotPitch, offset += dotPitch)
                    {
                        leader.Items.Add(dot);
                        leader.Offsets.Add(offset);
                    }

                    leader.Items.Add(_shaper.ShapeLate(new LateField(LateFieldKind.PageOf, index), LateFieldRoom, entryStyle));
                    leader.Offsets.Add(end + gap - x);
                    leader.Width = end + gap + room - x;
                    leader.Ascent = lines[i].Ascent;
                    _page.DrawLine(leader, x, _page.Y);
                    _pool.Return([leader]);
                }
            }

            _tree.Close();
            _pool.Return(lines);
        }

        _tree.Close(); // TOC
    }
}
