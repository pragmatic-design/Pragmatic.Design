using System.Linq.Expressions;

namespace Pragmatic.Persistence.ReportQueries.Engines.Documents;

/// <summary>The document field a member read names: the chain of members from the row, through the casts the catalog adds to its reads.</summary>
internal static class DocReportPath
{
    /// <summary><c>row.Member</c> → <c>Member</c>, <c>row.Reference!.Member</c> → <c>Reference.Member</c>; null for anything else.</summary>
    public static string? Of(Expression read)
    {
        var names = new Stack<string>();
        var node = read;
        while (true)
        {
            switch (node)
            {
                case UnaryExpression { NodeType: ExpressionType.Convert } convert:
                    node = convert.Operand;
                    continue;
                case MemberExpression member when member.Expression is not null:
                    names.Push(member.Member.Name);
                    node = member.Expression;
                    continue;
                case ParameterExpression when names.Count > 0:
                    return string.Join(".", names);
                default:
                    return null;
            }
        }
    }
}
