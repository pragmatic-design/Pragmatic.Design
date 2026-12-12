using System.Linq.Expressions;

namespace Pragmatic.Persistence.OptionSets;

/// <summary>
///     Where a query reads an option table, before the engine that runs it has put its own table there (<see cref="OptionLabels.Table{TOption}" />).
///     An engine that does not recognise it refuses the query as one it cannot translate.
/// </summary>
public sealed class OptionTableExpression : Expression
{
    internal OptionTableExpression(Type option, Type queryable)
    {
        Option = option;
        Type = queryable;
    }

    /// <summary>The option table's row type.</summary>
    public Type Option { get; }

    /// <inheritdoc />
    public override ExpressionType NodeType => ExpressionType.Extension;

    /// <inheritdoc />
    public override Type Type { get; }

    /// <inheritdoc />
    public override bool CanReduce => false;

    /// <inheritdoc />
    protected override Expression VisitChildren(ExpressionVisitor visitor) => this;

    /// <inheritdoc />
    public override string ToString() => $"OptionLabels.Table<{Option.Name}>()";
}
