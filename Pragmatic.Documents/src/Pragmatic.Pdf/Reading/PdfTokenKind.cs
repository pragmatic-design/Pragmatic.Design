using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Pragmatic.Pdf.Reading;

/// <summary>What a token is; the lexer does not interpret keywords, the parser does.</summary>
internal enum PdfTokenKind
{
    EndOfInput,
    Number,
    Name,
    LiteralString,
    HexString,
    ArrayOpen,
    ArrayClose,
    DictionaryOpen,
    DictionaryClose,
    BraceOpen,
    BraceClose,
    Keyword,
}
