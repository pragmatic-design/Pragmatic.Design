using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Documents.Pdf.Tests.Tagging;

/// <summary>
///     Walks a page's content, its streams joined, and reports every operator that paints (text shown, a path filled or
///     stroked, an image or form drawn, a shading) with the marked content it sits in: the innermost sequence that carries
///     an MCID, and whether any sequence around it is an artifact.
/// </summary>
internal static class MarkedOperators
{
    /// <summary>One painting operator: its name, the MCID of the content it belongs to (null for none), and whether it is in an artifact.</summary>
    public sealed record Painted(string Operator, int? Mcid, bool InArtifact);

    /// <summary>One marked-content sequence that carries an MCID: its tag and its MCID.</summary>
    public sealed record Sequence(string Tag, int Mcid);

    private static readonly HashSet<string> Painting = ["Tj", "TJ", "'", "\"", "f", "F", "f*", "B", "B*", "b", "b*", "S", "s", "Do", "sh", "BI"];

    public static (List<Painted> Painted, List<Sequence> Sequences) Walk(PdfDocumentReader reader, PdfPage page)
    {
        var content = PdfPageContent.Read(reader, page);
        var data = content.Span;
        var parser = new PdfObjectParser(content, reader);
        var operands = new List<PdfObject>();
        var open = new Stack<(int? Mcid, bool Artifact)>();
        var painted = new List<Painted>();
        var sequences = new List<Sequence>();
        var position = 0;
        while (true)
        {
            var lexer = new PdfLexer(data, position);
            var token = lexer.Next();
            if (token.Kind == PdfTokenKind.EndOfInput)
                break;
            if (token.Kind != PdfTokenKind.Keyword)
            {
                operands.Add(parser.Parse(ref position));
                continue;
            }

            position = lexer.Position;
            var op = System.Text.Encoding.ASCII.GetString(data.Slice(token.Start, token.Length));
            switch (op)
            {
                case "BMC":
                    open.Push((null, operands is [PdfName { Value: "Artifact" }]));
                    break;
                case "BDC":
                {
                    var tag = operands.Count >= 2 && operands[^2] is PdfName name ? name.Value : "";
                    int? mcid = operands.Count >= 1 && operands[^1] is PdfDictionary properties && properties["MCID"] is PdfNumber number ? (int)number.Value : null;
                    open.Push((mcid, tag == "Artifact"));
                    if (mcid is { } id)
                        sequences.Add(new Sequence(tag, id));
                    break;
                }
                case "EMC":
                    Assert.True(open.Count > 0, "an EMC without a sequence open");
                    open.Pop();
                    break;
                case "BI":
                    painted.Add(Mark(op, open));
                    position = data[position..].IndexOf("EI"u8) is var end and >= 0 ? position + end + 2 : data.Length;
                    break;
                default:
                    if (Painting.Contains(op))
                        painted.Add(Mark(op, open));
                    break;
            }

            operands.Clear();
        }

        Assert.True(open.Count == 0, "a marked-content sequence left open at the end of the page");
        return (painted, sequences);
    }

    private static Painted Mark(string op, Stack<(int? Mcid, bool Artifact)> open)
    {
        int? mcid = null;
        var artifact = false;
        foreach (var (id, isArtifact) in open)
        {
            mcid ??= id;
            artifact |= isArtifact;
        }

        return new Painted(op, mcid, artifact);
    }
}
