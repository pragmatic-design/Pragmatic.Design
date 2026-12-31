using Pragmatic.Pdf.Editing;
using Pragmatic.Pdf.Forms;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     What a signature permits to change after it (ISO 32000-1 §12.8.2.2 and §12.8.2.4): written as the signature's
///     <c>/Reference</c>, a signature reference dictionary for the DocMDP transform when it certifies the document and one for
///     FieldMDP when it locks fields, with the catalog's <c>/Perms</c> naming the certification and a new field's <c>/Lock</c>
///     naming its lock; and read back from the same places.
/// </summary>
internal static class SignaturePermissions
{
    /// <summary>The signature references, or null for an approval signature that locks nothing.</summary>
    public static PdfArray? References(PdfCertification? certification, PdfFieldLock? fieldLock, PdfObject? catalog)
    {
        if (certification is null && fieldLock is null)
            return null;
        var references = new PdfArray();
        if (certification is { } level)
        {
            references.Add(new PdfDictionary()
                .Set("Type", "SigRef")
                .Set("TransformMethod", "DocMDP")
                .Set("TransformParams", new PdfDictionary().Set("Type", "TransformParams").Set("P", (int)level).Set("V", "1.2")));
        }

        if (fieldLock is not null)
        {
            var reference = new PdfDictionary()
                .Set("Type", "SigRef")
                .Set("TransformMethod", "FieldMDP")
                .Set("TransformParams", Describe(new PdfDictionary().Set("Type", "TransformParams"), fieldLock).Set("V", "1.2"));
            // The standard asks FieldMDP for the object the analysis starts from; the catalog, as validators expect it.
            if (catalog is not null)
                reference.Set("Data", catalog);
            references.Add(reference);
        }

        return references;
    }

    /// <summary>A signature field's lock dictionary (Table 233).</summary>
    public static PdfDictionary LockDictionary(PdfFieldLock fieldLock) => Describe(new PdfDictionary().Set("Type", "SigFieldLock"), fieldLock);

    /// <summary>The lock a signature field's <c>/Lock</c>, or a FieldMDP transform's parameters, describe; null when neither is readable.</summary>
    public static PdfFieldLock? ReadLock(PdfEditSession session, PdfDictionary? description)
    {
        if (description is null)
            return null;
        var action = session.Get<PdfName>(description, "Action")?.Value switch
        {
            "All" => PdfFieldLockAction.All,
            "Include" => PdfFieldLockAction.Include,
            "Exclude" => PdfFieldLockAction.Exclude,
            _ => (PdfFieldLockAction?)null,
        };
        if (action is null)
            return null;
        var fields = new List<string>();
        if (session.Get<PdfArray>(description, "Fields") is { } names)
        {
            for (var i = 0; i < names.Count; i++)
            {
                if (session.Resolve(names[i]) is PdfString name)
                    fields.Add(PdfTextString.Decode(name.Bytes.Span));
            }
        }

        return new PdfFieldLock { Action = action.Value, Fields = action == PdfFieldLockAction.All ? [] : fields };
    }

    /// <summary>The certification level and the field lock a signature dictionary's references state.</summary>
    public static (PdfCertification? Certification, PdfFieldLock? FieldLock) Read(PdfEditSession session, PdfDictionary signature)
    {
        PdfCertification? certification = null;
        PdfFieldLock? fieldLock = null;
        if (session.Get<PdfArray>(signature, "Reference") is not { } references)
            return (null, null);
        for (var i = 0; i < references.Count; i++)
        {
            if (session.Resolve(references[i]) is not PdfDictionary reference)
                continue;
            var parameters = session.Get<PdfDictionary>(reference, "TransformParams");
            switch (session.Get<PdfName>(reference, "TransformMethod")?.Value)
            {
                case "DocMDP":
                    certification = Level(session, parameters);
                    break;
                case "FieldMDP":
                    fieldLock = ReadLock(session, parameters);
                    break;
            }
        }

        return (certification, fieldLock);
    }

    /// <summary>The level the document is certified at, from the signature its catalog's <c>/Perms</c> names; null when it is not certified.</summary>
    public static PdfCertification? DocumentCertification(PdfEditSession session)
    {
        var signature = session.Get<PdfDictionary>(session.Get<PdfDictionary>(session.Catalog, "Perms"), "DocMDP");
        if (signature is null)
            return null;
        // A /Perms entry that names a signature stating no level is a certification still: the strictest reading holds.
        return Read(session, signature).Certification ?? PdfCertification.NoChanges;
    }

    /// <summary>Whether a field of the form is signed.</summary>
    public static bool AnySigned(PdfEditSession session, FormTree tree)
        => tree.Nodes.Exists(n => n.Field.Type == PdfFieldType.Signature && session.Get<PdfDictionary>(session.Lookup(n.Reference) as PdfDictionary, "V") is not null);

    /// <summary>The level a DocMDP transform states: 2 when absent, as the standard has it; an out-of-range one read as the strictest.</summary>
    private static PdfCertification Level(PdfEditSession session, PdfDictionary? parameters)
        => session.Get<PdfNumber>(parameters, "P")?.Value switch
        {
            null => PdfCertification.FormFilling,
            2 => PdfCertification.FormFilling,
            3 => PdfCertification.FormFillingAndAnnotations,
            _ => PdfCertification.NoChanges,
        };

    private static PdfDictionary Describe(PdfDictionary dictionary, PdfFieldLock fieldLock)
    {
        dictionary.Set("Action", fieldLock.Action switch
        {
            PdfFieldLockAction.All => "All",
            PdfFieldLockAction.Include => "Include",
            _ => "Exclude",
        });
        if (fieldLock.Action != PdfFieldLockAction.All)
        {
            var fields = new PdfArray();
            foreach (var field in fieldLock.Fields)
                fields.Add(PdfString.FromText(field));
            dictionary.Set("Fields", fields);
        }

        return dictionary;
    }
}
