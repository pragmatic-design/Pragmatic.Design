using System.Buffers;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Writing;

/// <summary>
///     An object of a read document written as the bytes the source holds, every <c>n g R</c> in them replaced by the
///     number the copier mapped it to: nothing of it is parsed into objects, which is most of what copying a page
///     allocated. Only the copier makes one, after a scan that found the value well formed and every reference in it,
///     and it never makes one for a file written encrypted, whose strings could not be sealed on the way out.
/// </summary>
internal sealed class PdfVerbatimObject(PdfObjectCopier copier, PdfDocumentReader source, ReadOnlyMemory<byte> data, int start, int end) : PdfObject
{
    public override void WriteTo(IBufferWriter<byte> output) => WriteTo(output, null);

    public override void WriteTo(IBufferWriter<byte> output, Func<byte[], byte[]>? encryptString)
    {
        if (encryptString is not null)
            throw new InvalidOperationException("An object copied as bytes cannot be encrypted on the way out.");

        var span = data.Span;
        var lexer = new PdfLexer(span[..end], start);
        var copied = start;
        while (true)
        {
            var token = lexer.Next();
            if (token.Kind == PdfTokenKind.EndOfInput)
                break;
            if (token.Kind != PdfTokenKind.Number || !lexer.IsInteger(token))
                continue;

            var peek = lexer;
            var generation = peek.Next();
            if (generation.Kind != PdfTokenKind.Number || !peek.IsInteger(generation))
                continue;
            var keyword = peek.Next();
            if (!peek.KeywordIs(keyword, "R"u8))
                continue;

            output.Write(span[copied..token.Start]);
            var target = copier.Mapped(source, new PdfReference((int)lexer.NumberValue(token), (int)lexer.NumberValue(generation)));
            PdfNumber.WriteNumber(output, target.Number);
            output.Write(" "u8);
            PdfNumber.WriteNumber(output, target.Generation);
            output.Write(" R"u8);
            copied = keyword.Start + keyword.Length;
            lexer = peek;
        }

        output.Write(span[copied..end]);
    }
}
