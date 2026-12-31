using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     One operand of a content stream operator, held without the object a parser would make: a number by its value, a
///     string by where its token lies in the content, an array by where its items lie in <see cref="ContentOperands" />, and
///     anything else (a name, a dictionary, a boolean) as the object.
/// </summary>
/// <param name="Kind">
///     <see cref="PdfTokenKind.Number" />, <see cref="PdfTokenKind.LiteralString" />, <see cref="PdfTokenKind.HexString" />,
///     <see cref="PdfTokenKind.ArrayOpen" />, or <see cref="PdfTokenKind.Keyword" /> for an operand held as its object.
/// </param>
/// <param name="Number">The value of a number.</param>
/// <param name="Start">Where a string's token starts in the content, or an array's first item.</param>
/// <param name="Length">How long a string's token is, or how many items an array has.</param>
/// <param name="Object">The object of an operand held as one; null otherwise.</param>
internal readonly record struct ContentOperand(PdfTokenKind Kind, double Number, int Start, int Length, PdfObject? Object)
{
    public bool IsString => Kind is PdfTokenKind.LiteralString or PdfTokenKind.HexString;
}
