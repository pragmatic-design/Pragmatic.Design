namespace Pragmatic.Pdf;

/// <summary>What changed in a document after a signature, as <see cref="PdfDocumentChange" /> reports it.</summary>
public enum PdfChangeKind
{
    /// <summary>A form field's value changed.</summary>
    FieldFilled,

    /// <summary>A signature field was signed.</summary>
    SignatureAdded,

    /// <summary>A form field was added.</summary>
    FieldAdded,

    /// <summary>A form field was removed.</summary>
    FieldRemoved,

    /// <summary>An annotation other than a field's widget was added to a page.</summary>
    AnnotationAdded,

    /// <summary>An annotation other than a field's widget was changed.</summary>
    AnnotationChanged,

    /// <summary>An annotation other than a field's widget was removed.</summary>
    AnnotationRemoved,

    /// <summary>A page was added.</summary>
    PageAdded,

    /// <summary>A page was removed.</summary>
    PageRemoved,

    /// <summary>A page's content, resources or boxes changed.</summary>
    PageChanged,

    /// <summary>Something else the document's catalog holds changed: its outline, names, actions or metadata.</summary>
    DocumentChanged,

    /// <summary>A document time-stamp was added: permitted at every level of certification, as validation data is.</summary>
    TimestampAdded,
}
