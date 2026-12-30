using Pragmatic.Pdf.Objects;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     A link painted on a page: its rectangle in PDF coordinates, its target (a URI, or <c>#</c> and a named destination), the
///     text it covers, and the annotation object and parent tree key its Link element gave it.
/// </summary>
internal readonly record struct PageLink(string Href, double Left, double Bottom, double Right, double Top, string Text, PdfReference Annotation, int Key);
