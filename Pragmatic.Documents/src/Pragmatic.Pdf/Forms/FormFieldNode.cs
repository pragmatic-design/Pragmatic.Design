using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Forms;

/// <summary>A terminal field of the form: what is read of it, its dictionary's reference, its widgets and its flags.</summary>
internal sealed record FormFieldNode(PdfFormField Field, PdfReference Reference, List<PdfReference> Widgets, int Flags);
