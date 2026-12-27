namespace Pragmatic.Pdf;

/// <summary>
///     What a person who opens an encrypted file with the user password may do (ISO 32000-1 §7.6.3.2, table 22). The owner
///     password opens it with every permission. A viewer enforces them; the file only states them.
/// </summary>
[Flags]
public enum PdfPermissions
{
    /// <summary>Nothing beyond reading.</summary>
    None = 0,

    /// <summary>Print, at a quality the viewer may lower unless <see cref="PrintHighQuality" /> is also given.</summary>
    Print = 1 << 2,

    /// <summary>Change the content other than by the operations the other permissions name.</summary>
    Modify = 1 << 3,

    /// <summary>Copy or extract text and graphics.</summary>
    CopyContent = 1 << 4,

    /// <summary>Add or change annotations and, with <see cref="Modify" />, fill and create form fields.</summary>
    Annotate = 1 << 5,

    /// <summary>Fill the form's fields, signature fields included, even without <see cref="Annotate" />.</summary>
    FillForms = 1 << 8,

    /// <summary>Extract text and graphics for accessibility.</summary>
    ExtractForAccessibility = 1 << 9,

    /// <summary>Insert, rotate and delete pages, and make bookmarks and thumbnails, even without <see cref="Modify" />.</summary>
    Assemble = 1 << 10,

    /// <summary>Print at full quality.</summary>
    PrintHighQuality = 1 << 11,

    /// <summary>Every permission.</summary>
    All = Print | Modify | CopyContent | Annotate | FillForms | ExtractForAccessibility | Assemble | PrintHighQuality,
}
