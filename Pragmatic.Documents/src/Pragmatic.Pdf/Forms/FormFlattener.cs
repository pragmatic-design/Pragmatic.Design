using System.Globalization;
using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Graphics;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Forms;

/// <summary>
///     Paints each visible widget's normal appearance into its page, where the widget was, and removes the widgets and the form.
///     The page's own content is wrapped in <c>q … Q</c> so no state it leaves behind moves what is painted after it. Every page
///     is worked out before any changes.
/// </summary>
internal static class FormFlattener
{
    public static void Flatten(PdfEditSession session)
    {
        var changes = new List<(PdfPageEntry Page, PdfArray Kept, ContentStreamBuilder? Content, PdfDictionary XObjects)>();
        try
        {
            foreach (var page in session.Pages)
            {
                if (session.Get<PdfArray>(page.Dictionary, "Annots") is not { Count: > 0 } annots)
                    continue;
                session.Reader.Budget.CheckTime();
                var kept = new PdfArray();
                var xobjects = new PdfDictionary();
                var existing = session.Get<PdfDictionary>(session.Get<PdfDictionary>(page.Dictionary, "Resources"), "XObject");
                ContentStreamBuilder? content = null;
                var next = 0;
                for (var i = 0; i < annots.Count; i++)
                {
                    if (session.Resolve(annots[i]) is not PdfDictionary annotation || session.Get<PdfName>(annotation, "Subtype")?.Value != "Widget")
                    {
                        kept.Add(annots[i]);
                        continue;
                    }

                    var flags = session.Get<PdfNumber>(annotation, "F") is { } f && double.IsFinite(f.Value) ? (int)Math.Clamp(f.Value, 0, int.MaxValue) : 0;
                    if ((flags & (FieldFlags.AnnotationHidden | FieldFlags.AnnotationNoView)) != 0
                        || NormalAppearance(session, annotation) is not PdfIndirect appearance // a stream is always an object of its own
                        || session.Resolve(appearance) is not PdfStream stream
                        || session.Get<PdfArray>(annotation, "Rect") is not { Count: 4 } rectArray)
                        continue;

                    string name;
                    do
                        name = "PragmaticField" + next++.ToString(CultureInfo.InvariantCulture);
                    while (existing?[name] is not null);
                    content ??= new ContentStreamBuilder(1024);
                    Paint(session, content, stream, Rect(session, rectArray), name);
                    xobjects.Set(name, appearance);
                }

                if (kept.Count != annots.Count)
                    changes.Add((page, kept, content, xobjects));
            }

            var catalog = session.Catalog;
            if (changes.Count == 0 && catalog["AcroForm"] is null)
                return;
            foreach (var (page, kept, content, xobjects) in changes)
                Apply(session, page, kept, content, xobjects);
            if (catalog["AcroForm"] is not null)
            {
                var copy = FormObjects.Copy(catalog);
                copy.Remove("AcroForm");
                session.ReplaceCatalog(copy);
            }
        }
        finally
        {
            foreach (var change in changes)
                change.Content?.Dispose();
        }
    }

    /// <summary>The widget's normal appearance: the stream, or the stream of its current state.</summary>
    private static PdfObject? NormalAppearance(PdfEditSession session, PdfDictionary annotation)
    {
        var normal = session.Get<PdfDictionary>(annotation, "AP")?["N"];
        return session.Resolve(normal) switch
        {
            PdfStream => normal,
            PdfDictionary states when session.Get<PdfName>(annotation, "AS")?.Value is { } state => states[state],
            _ => null,
        };
    }

    /// <summary>Draws the form fitted to the rectangle: its box, through its matrix, mapped onto the rectangle (ISO 32000-1 §12.5.5).</summary>
    private static void Paint(PdfEditSession session, ContentStreamBuilder content, PdfStream stream, PdfRectangle rect, string name)
    {
        var box = session.Get<PdfArray>(stream, "BBox") is { Count: 4 } b ? Rect(session, b) : new PdfRectangle(0, 0, rect.Width, rect.Height);
        Span<double> m = [1, 0, 0, 1, 0, 0];
        if (session.Get<PdfArray>(stream, "Matrix") is { Count: 6 } matrix)
        {
            for (var i = 0; i < 6; i++)
                m[i] = session.Resolve(matrix[i]) is PdfNumber n && double.IsFinite(n.Value) ? n.Value : m[i];
        }

        var x0 = double.MaxValue;
        var y0 = double.MaxValue;
        var x1 = double.MinValue;
        var y1 = double.MinValue;
        Span<(double X, double Y)> corners = [(box.Left, box.Bottom), (box.Right, box.Bottom), (box.Left, box.Top), (box.Right, box.Top)];
        foreach (var (x, y) in corners)
        {
            var tx = m[0] * x + m[2] * y + m[4];
            var ty = m[1] * x + m[3] * y + m[5];
            x0 = Math.Min(x0, tx);
            y0 = Math.Min(y0, ty);
            x1 = Math.Max(x1, tx);
            y1 = Math.Max(y1, ty);
        }

        var sx = x1 - x0 > 1e-6 ? rect.Width / (x1 - x0) : 1;
        var sy = y1 - y0 > 1e-6 ? rect.Height / (y1 - y0) : 1;
        content.SaveState();
        content.Transform(sx, 0, 0, sy, rect.Left - x0 * sx, rect.Bottom - y0 * sy);
        content.DrawForm(name);
        content.RestoreState();
    }

    private static void Apply(PdfEditSession session, PdfPageEntry page, PdfArray kept, ContentStreamBuilder? content, PdfDictionary xobjects)
    {
        if (content is not null)
        {
            var update = session.Update;
            var contents = new PdfArray();
            contents.Add(update.AddStream(new PdfDictionary(), "q\n"u8.ToArray()));
            var existing = page.Dictionary["Contents"];
            switch (session.Resolve(existing))
            {
                case PdfArray array:
                    for (var i = 0; i < array.Count; i++)
                        contents.Add(array[i]);
                    break;
                case PdfStream when existing is not null:
                    contents.Add(existing);
                    break;
            }

            contents.Add(update.AddStream(new PdfDictionary(), "\nQ\n"u8.ToArray()));
            contents.Add(update.AddStream(new PdfDictionary(), content.Written.ToArray()));
            page.Dictionary.Set("Contents", contents);

            // The resources copied with the appearances among the XObjects: the originals, which other pages may share, stay.
            var resources = FormObjects.Copy(session.Get<PdfDictionary>(page.Dictionary, "Resources"));
            var merged = FormObjects.Copy(session.Get<PdfDictionary>(resources, "XObject"));
            foreach (var (key, value) in xobjects.Entries)
                merged.Set(key, value);
            resources.Set("XObject", merged);
            page.Dictionary.Set("Resources", resources);
        }

        if (kept.Count > 0)
            page.Dictionary.Set("Annots", kept);
        else
            page.Dictionary.Remove("Annots");
        session.Changed(page);
    }

    private static PdfRectangle Rect(PdfEditSession session, PdfArray rect)
    {
        Span<double> v = stackalloc double[4];
        for (var i = 0; i < 4; i++)
            v[i] = session.Resolve(rect[i]) is PdfNumber n && double.IsFinite(n.Value) ? n.Value : 0;
        return PdfRectangle.FromCorners(v[0], v[1], v[2], v[3]);
    }
}
