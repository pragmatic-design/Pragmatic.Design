using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;
using Pragmatic.Persistence.OptionSets;

namespace Pragmatic.Persistence.EFCore.Interceptors;

/// <summary>
///     Replaces each option table's stand-in (<see cref="OptionLabels.Table{TOption}" />, which EF Core has already evaluated and replaced
///     with its <see cref="OptionTableExpression" />) with the query root of the table, from the context's model.
/// </summary>
internal sealed class OptionTableRootVisitor(IModel? model) : ExpressionVisitor
{
    protected override Expression VisitExtension(Expression node)
    {
        if (node is not OptionTableExpression table)
            return base.VisitExtension(node);

        // Matched on the model's own types, not FindEntityType(Type): the type comes out of the expression, which the trimmer cannot follow.
        var entityType = model?.GetEntityTypes().FirstOrDefault(e => e.ClrType == table.Option && !e.HasSharedClrType)
                         ?? throw new InvalidOperationException(
                             $"A projection reads an option label from {table.Option.Name}, which this context does not map: the option table belongs to the boundary whose entities declare [TenantOptions].");
        return new EntityQueryRootExpression(entityType);
    }
}
