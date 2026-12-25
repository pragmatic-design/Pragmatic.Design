namespace Pragmatic.Documents.Pdf.Tests.Parity;

/// <summary>One page operation on files of the corpus: a count or a split of one file, or a merge of several.</summary>
internal sealed record OperationCase(string Name, OperationKind Kind, string[] Inputs, uint From = 0, uint To = 0)
{
    public override string ToString() => Name;
}
