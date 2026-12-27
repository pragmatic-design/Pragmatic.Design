using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     The built-in encoding of a Type 1 font program (Adobe Type 1 Font Format §2.2): in the clear-text
///     portion before <c>eexec</c>, either <c>/Encoding StandardEncoding def</c> or an array filled with
///     <c>dup code /name put</c> entries. What a symbolic Type 1 font means by its codes when the PDF
///     gives no encoding of its own.
/// </summary>
internal static class Type1Encoding
{
    /// <summary>The 256 glyph names, or null when the program has no readable encoding.</summary>
    public static string?[]? Read(ReadOnlySpan<byte> program)
    {
        var end = program.IndexOf("eexec"u8);
        var clear = end < 0 ? program : program[..end];
        var at = clear.IndexOf("/Encoding"u8);
        if (at < 0)
            return null;

        var lexer = new PdfLexer(clear, at + "/Encoding".Length);
        var first = lexer.Next();
        if (first.Kind == PdfTokenKind.Keyword && lexer.KeywordIs(first, "StandardEncoding"u8))
            return (string?[])GlyphNames.Standard.Clone();

        var names = new string?[256];
        var depth = 0;
        var token = first;
        while (token.Kind != PdfTokenKind.EndOfInput)
        {
            if (token.Kind == PdfTokenKind.BraceOpen)
            {
                depth++;
            }
            else if (token.Kind == PdfTokenKind.BraceClose)
            {
                depth = Math.Max(0, depth - 1);
            }
            else if (depth == 0 && token.Kind == PdfTokenKind.Keyword)
            {
                if (lexer.KeywordIs(token, "dup"u8))
                {
                    var code = lexer.Next();
                    var name = lexer.Next();
                    var put = lexer.Next();
                    if (code.Kind == PdfTokenKind.Number && name.Kind == PdfTokenKind.Name && lexer.KeywordIs(put, "put"u8))
                    {
                        var c = (int)lexer.NumberValue(code);
                        if (c is >= 0 and < 256)
                            names[c] = lexer.NameValue(name);
                    }
                }
                else if (lexer.KeywordIs(token, "def"u8) || lexer.KeywordIs(token, "readonly"u8))
                {
                    break;
                }
            }

            token = lexer.Next();
        }

        return names;
    }
}
