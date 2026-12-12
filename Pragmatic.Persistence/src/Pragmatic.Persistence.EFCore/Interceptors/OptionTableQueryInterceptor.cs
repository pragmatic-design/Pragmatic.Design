using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Pragmatic.Persistence.EFCore.Interceptors;

/// <summary>
///     Puts the context's option table where a generated projection names it with <see cref="OptionSets.OptionLabels.Table{TOption}" />, so the
///     label of an option kept in a table is read by a subquery in the same query as the row, under the same filters (the tenant's among them).
/// </summary>
/// <remarks>
///     Runs once per compiled query: EF Core caches what it compiles, and the table a call names depends on the model alone.
/// </remarks>
public sealed class OptionTableQueryInterceptor : IQueryExpressionInterceptor
{
    /// <summary>One instance serves every context: it keeps no state.</summary>
    public static OptionTableQueryInterceptor Instance { get; } = new();

    /// <inheritdoc />
    public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData)
        => new OptionTableRootVisitor(eventData.Context?.Model).Visit(queryExpression);
}
