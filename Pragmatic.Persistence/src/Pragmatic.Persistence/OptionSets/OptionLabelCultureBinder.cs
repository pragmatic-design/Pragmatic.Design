using System.Linq.Expressions;
using System.Reflection;

namespace Pragmatic.Persistence.OptionSets;

/// <summary>Replaces <see cref="OptionLabels.Culture" /> with the culture's name, as a constant (<see cref="OptionLabels.InCulture{T, TResult}" />).</summary>
internal sealed class OptionLabelCultureBinder(MemberInfo cultureMember, string culture) : ExpressionVisitor
{
    protected override Expression VisitMember(MemberExpression node)
        => node.Expression is null && node.Member == cultureMember ? Expression.Constant(culture) : base.VisitMember(node);
}
