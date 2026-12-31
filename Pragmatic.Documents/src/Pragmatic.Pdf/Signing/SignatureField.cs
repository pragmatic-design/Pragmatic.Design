using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Forms;
using Pragmatic.Pdf.Graphics;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     The field a signature fills: an empty signature field the form has, its value set and its widget drawn, with an image
///     beside the text when one is given; or a new field merged with its widget on the page named, visible or not. The form
///     gets the flags that say it holds signatures and that the file is to be updated by appending (ISO 32000-1 §12.7.2,
///     SigFlags 3).
/// </summary>
internal static class SignatureField
{
    public static void Place(PdfEditSession session, FormTree tree, FormFieldNode? existing, PdfSignatureOptions options, PdfReference signature, string appearance, PdfImage? image)
    {
        var roots = new PdfArray();
        if (session.Get<PdfArray>(tree.Form, "Fields") is { } fields)
        {
            for (var i = 0; i < fields.Count; i++)
                roots.Add(fields[i]);
        }

        PdfReference fieldReference;
        PdfReference widgetReference;
        PdfRectangle? bounds;
        PdfDictionary field;
        if (existing is not null)
        {
            fieldReference = existing.Reference;
            widgetReference = existing.Widgets.Count > 0 ? existing.Widgets[0] : existing.Reference;
            bounds = existing.Field.Bounds is { Width: > 0, Height: > 0 } b ? b : null;
            field = FormObjects.Copy(session.Lookup(fieldReference) as PdfDictionary);
        }
        else
        {
            var page = session.Pages[options.Page - 1];
            fieldReference = widgetReference = session.Update.Allocate();
            bounds = options.Bounds;
            var rect = bounds ?? new PdfRectangle(0, 0, 0, 0);
            field = new PdfDictionary()
                .Set("Type", "Annot")
                .Set("Subtype", "Widget")
                .Set("FT", "Sig")
                .SetText("T", options.FieldName)
                .Set("Rect", PdfArray.OfNumbers(rect.Left, rect.Bottom, rect.Right, rect.Top))
                .Set("P", page.Reference)
                .Set("F", FieldFlags.AnnotationPrint | (bounds is null ? FieldFlags.AnnotationHidden : 0));
            roots.Add(fieldReference);

            var annots = new PdfArray();
            if (session.Get<PdfArray>(page.Dictionary, "Annots") is { } list)
            {
                for (var i = 0; i < list.Count; i++)
                    annots.Add(list[i]);
            }

            page.Dictionary.Set("Annots", annots.Add(fieldReference));
            session.Changed(page);
        }

        field.Set("V", signature);
        if (options.FieldLock is { } fieldLock)
            field.Set("Lock", SignaturePermissions.LockDictionary(fieldLock));
        var widget = widgetReference.Number == fieldReference.Number ? field : FormObjects.Copy(session.Lookup(widgetReference) as PdfDictionary);
        if (bounds is { } visible)
        {
            var appearances = new FieldAppearances(session, options.FontFamily);
            widget.Set("MK", new PdfDictionary().Set("BC", PdfArray.OfNumbers(0.6, 0.6, 0.6)));
            var size = Math.Clamp(visible.Height / 5, 6, 11);
            var da = new DefaultAppearance(size, 0, 0, 0);
            widget.Set("AP", new PdfDictionary().Set("N", image is null
                ? appearances.Text(widget, visible, appearance, da, 0, multiline: true)
                : appearances.Signature(widget, visible, appearance, image, da)));
            appearances.Finish();
        }

        session.Update.Set(fieldReference, field);
        if (!ReferenceEquals(widget, field))
            session.Update.Set(widgetReference, widget);

        var form = FormObjects.Copy(tree.Form);
        form.Set("Fields", roots).Set("SigFlags", 3);
        if (session.Catalog["AcroForm"] is PdfIndirect indirect)
        {
            session.Update.Set(indirect.Reference, form);
        }
        else
        {
            var catalog = FormObjects.Copy(session.Catalog);
            catalog.Set("AcroForm", session.Update.Add(form));
            session.ReplaceCatalog(catalog);
        }
    }
}
