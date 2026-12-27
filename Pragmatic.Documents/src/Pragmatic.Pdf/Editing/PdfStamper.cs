using System.Globalization;
using Pragmatic.Pdf.Graphics;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Editing;

/// <summary>
///     Paints stamps onto the pages of an edit. Each stamp becomes a form XObject with resources of its own; a page's content
///     is wrapped in <c>q … Q</c> with the stamps drawn before or after it, so nothing of the original content stream changes,
///     and no state it leaves behind (a transform, a colour) reaches the stamps.
/// </summary>
internal static class PdfStamper
{
    // Line metrics as a fraction of the size: the baseline sits this far below the top of its line.
    private const double LineHeight = 1.2;
    private const double Baseline = 0.9;

    public static void Stamp(PdfEditSession session, IReadOnlyList<PdfStamp> stamps)
    {
        var images = Images(stamps);
        var update = session.Update;
        var text = new StampText(update);
        var infos = session.PageInfos();
        var pageCount = session.Pages.Count;
        var forms = new Dictionary<(int Stamp, string Text), (PdfReference Form, double Width, double Height)>();
        var wrapped = new List<(PdfPageEntry Page, PdfDictionary Dictionary)>();

        for (var index = 0; index < pageCount; index++)
        {
            var number = index + 1;
            using var under = new ContentStreamBuilder(256);
            using var over = new ContentStreamBuilder(256);
            var xobjects = new PdfDictionary();
            var existing = ExistingXObjects(session, session.Pages[index]);
            var next = 0;
            for (var s = 0; s < stamps.Count; s++)
            {
                var stamp = stamps[s];
                if (stamp.Pages is not null && !stamp.Pages.Contains(number))
                    continue;
                var filled = Fill(stamp.Text, number, pageCount);
                if (!forms.TryGetValue((s, filled ?? ""), out var form))
                {
                    form = Form(update, text, stamp, filled, images[s]);
                    forms[(s, filled ?? "")] = form;
                }

                // A name the page's resources do not hold yet: a page stamped before, by this library too, keeps its stamps.
                string name;
                do
                    name = "PragmaticStamp" + next++.ToString(CultureInfo.InvariantCulture);
                while (existing?[name] is not null);
                xobjects.Set(name, form.Form);
                Place(stamp.Underneath ? under : over, infos[index], stamp, name, form.Width, form.Height);
            }

            if (xobjects.Count > 0)
                wrapped.Add((session.Pages[index], Wrap(session, session.Pages[index], under, over, xobjects)));
        }

        text.Finish();
        foreach (var (page, dictionary) in wrapped)
        {
            foreach (var (key, value) in dictionary.Entries)
                page.Dictionary.Set(key, value);
            session.Changed(page);
        }
    }

    /// <summary>Every stamp's image, opened before anything is written, so a stamp that cannot be drawn leaves the document as it was.</summary>
    private static PdfImage?[] Images(IReadOnlyList<PdfStamp> stamps)
    {
        var images = new PdfImage?[stamps.Count];
        for (var i = 0; i < stamps.Count; i++)
        {
            if (stamps[i].Image is not { } bytes)
                continue;
            try
            {
                images[i] = PdfImage.Open(bytes.Span);
            }
            catch (PdfImageException e)
            {
                throw new ArgumentException($"Stamp {i}'s image is neither a PNG nor a JPEG this library reads: {e.Message}", nameof(stamps), e);
            }
        }

        return images;
    }

    private static string? Fill(string? text, int page, int pages) => text?
        .Replace("{page}", page.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
        .Replace("{pages}", pages.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

    /// <summary>The form XObject of a stamp: the image on top, centred, and the text below it, left-aligned.</summary>
    private static (PdfReference Form, double Width, double Height) Form(PdfIncrementalUpdate update, StampText text, PdfStamp stamp, string? filled, PdfImage? image)
    {
        var lines = filled is { Length: > 0 } ? text.Shape(filled, stamp.FontFamily, stamp.FontSize) : [];
        var textWidth = 0.0;
        foreach (var line in lines)
            textWidth = Math.Max(textWidth, line.Width);
        var textHeight = lines.Count * stamp.FontSize * LineHeight;
        var (imageWidth, imageHeight) = image is null ? (0, 0) : ImageSize(stamp, image);
        var width = Math.Max(textWidth, imageWidth);
        var height = textHeight + imageHeight;

        using var content = new ContentStreamBuilder(512);
        var resources = new PdfDictionary();
        if (stamp.Opacity < 1)
        {
            resources.Set("ExtGState", new PdfDictionary().Set("GS0", new PdfDictionary().Set("Type", "ExtGState").Set("ca", stamp.Opacity).Set("CA", stamp.Opacity)));
            content.SetGraphicsState("GS0");
        }

        if (image is not null)
        {
            resources.Set("XObject", new PdfDictionary().Set("Im0", image.Write(update)));
            content.DrawImage("Im0", (width - imageWidth) / 2, height - imageHeight, imageWidth, imageHeight);
        }

        if (lines.Count > 0)
        {
            resources.Set("Font", StampText.Resources(lines));
            content.SetFillColor(stamp.Color.R, stamp.Color.G, stamp.Color.B);
            content.BeginText();
            for (var i = 0; i < lines.Count; i++)
            {
                content.SetTextPosition(0, textHeight - (i * LineHeight + Baseline) * stamp.FontSize);
                foreach (var run in lines[i].Runs)
                {
                    content.SetFont(run.Font.ResourceName, stamp.FontSize);
                    content.ShowGlyphs(run.Glyphs, run.Adjustments);
                }
            }

            content.EndText();
        }

        var dictionary = new PdfDictionary()
            .Set("Type", "XObject")
            .Set("Subtype", "Form")
            .Set("BBox", PdfArray.OfNumbers(0, 0, width, height))
            .Set("Resources", resources);
        return (update.AddStream(dictionary, content.Written.ToArray()), width, height);
    }

    private static (double Width, double Height) ImageSize(PdfStamp stamp, PdfImage image)
    {
        var ratio = image.Height / (double)image.Width;
        return (stamp.ImageWidth, stamp.ImageHeight) switch
        {
            ({ } w, { } h) => (w, h),
            ({ } w, null) => (w, w * ratio),
            (null, { } h) => (h / ratio, h),
            _ => (image.Width, image.Height),
        };
    }

    /// <summary>Draws a form on a page: anchored in the orientation the page is shown in, turned about its own centre.</summary>
    private static void Place(ContentStreamBuilder content, PdfPageInfo page, PdfStamp stamp, string name, double width, double height)
    {
        var box = page.CropBox;
        var swap = page.Rotation is 90 or 270;
        var shownWidth = swap ? box.Height : box.Width;
        var shownHeight = swap ? box.Width : box.Height;

        var x = stamp.Anchor switch
        {
            PdfStampAnchor.TopLeft or PdfStampAnchor.MiddleLeft or PdfStampAnchor.BottomLeft => stamp.Margin,
            PdfStampAnchor.TopRight or PdfStampAnchor.MiddleRight or PdfStampAnchor.BottomRight => shownWidth - stamp.Margin - width,
            _ => (shownWidth - width) / 2,
        } + stamp.OffsetX;
        var y = stamp.Anchor switch
        {
            PdfStampAnchor.TopLeft or PdfStampAnchor.TopCenter or PdfStampAnchor.TopRight => shownHeight - stamp.Margin - height,
            PdfStampAnchor.BottomLeft or PdfStampAnchor.BottomCenter or PdfStampAnchor.BottomRight => stamp.Margin,
            _ => (shownHeight - height) / 2,
        } + stamp.OffsetY;

        content.SaveState();
        // Into the shown orientation: the box's origin, then the turn the viewer applies, undone.
        content.Transform(1, 0, 0, 1, box.Left, box.Bottom);
        switch (page.Rotation)
        {
            case 90:
                content.Transform(0, 1, -1, 0, box.Width, 0);
                break;
            case 180:
                content.Transform(-1, 0, 0, -1, box.Width, box.Height);
                break;
            case 270:
                content.Transform(0, -1, 1, 0, 0, box.Height);
                break;
        }

        if (stamp.Rotation != 0)
        {
            var radians = stamp.Rotation * Math.PI / 180;
            var cos = Math.Cos(radians);
            var sin = Math.Sin(radians);
            var cx = x + width / 2;
            var cy = y + height / 2;
            content.Transform(cos, sin, -sin, cos, cx - cos * cx + sin * cy, cy - sin * cx - cos * cy);
        }

        content.Transform(1, 0, 0, 1, x, y);
        content.DrawForm(name);
        content.RestoreState();
    }

    private static PdfDictionary? ExistingXObjects(PdfEditSession session, PdfPageEntry page)
        => session.Get<PdfDictionary>(session.Get<PdfDictionary>(page.Dictionary, "Resources"), "XObject");

    /// <summary>The entries a stamped page gets: its content wrapped with the stamps around it, and resources naming the forms.</summary>
    private static PdfDictionary Wrap(PdfEditSession session, PdfPageEntry page, ContentStreamBuilder under, ContentStreamBuilder over, PdfDictionary xobjects)
    {
        var update = session.Update;
        var contents = new PdfArray();
        if (under.Length > 0)
            contents.Add(update.AddStream(new PdfDictionary(), under.Written.ToArray()));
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
        if (over.Length > 0)
            contents.Add(update.AddStream(new PdfDictionary(), over.Written.ToArray()));

        // The resources copied with the forms added to their XObjects: the original dictionaries, which other pages may
        // share, are not changed.
        var resources = new PdfDictionary();
        if (session.Get<PdfDictionary>(page.Dictionary, "Resources") is { } existingResources)
        {
            foreach (var (key, value) in existingResources.Entries)
                resources.Set(key, value);
        }

        var merged = new PdfDictionary();
        if (ExistingXObjects(session, page) is { } existingXObjects)
        {
            foreach (var (key, value) in existingXObjects.Entries)
                merged.Set(key, value);
        }

        foreach (var (key, value) in xobjects.Entries)
            merged.Set(key, value);
        resources.Set("XObject", merged);
        return new PdfDictionary().Set("Contents", contents).Set("Resources", resources);
    }
}
