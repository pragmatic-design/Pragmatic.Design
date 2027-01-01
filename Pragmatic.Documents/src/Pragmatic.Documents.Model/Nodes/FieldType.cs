namespace Pragmatic.Documents.Model;

/// <summary>Supported dynamic field types.</summary>
public enum FieldType
{
    /// <summary>The page's number, or its label when its section has a <see cref="DocumentPage.PageLabel" />.</summary>
    Page,

    /// <summary>The number of pages in the document.</summary>
    NumPages,

    Date,
    Time,
    FileName,

    /// <summary>The page's number within its section (its <see cref="DocumentPage" />), from 1.</summary>
    SectionPage,

    /// <summary>The number of pages in the page's section.</summary>
    SectionPages,

    /// <summary>The document's <see cref="DocumentModel.Title" />; empty when it has none.</summary>
    Title,

    /// <summary>The document's <see cref="DocumentModel.Author" />; empty when it has none.</summary>
    Author,
}
