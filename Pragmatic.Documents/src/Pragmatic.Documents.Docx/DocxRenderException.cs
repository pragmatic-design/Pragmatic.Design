namespace Pragmatic.Documents.Docx;

/// <summary>
///     The model asks for something WordprocessingML cannot say, or that this renderer does not write: thrown before the
///     package is written, with what was asked and where, instead of a document that silently leaves it out.
/// </summary>
public sealed class DocxRenderException(string message) : Exception(message);
