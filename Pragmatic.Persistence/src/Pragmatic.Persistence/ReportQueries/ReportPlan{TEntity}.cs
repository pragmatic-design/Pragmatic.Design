using System.Linq.Expressions;
using Pragmatic.Persistence.Expressions;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     A report query over <typeparamref name="TEntity" />, checked and resolved to the generated reads of its members: what an engine runs.
///     EF Core and the Sql engine run <see cref="Compose" /> over the entity's filtered root; the documents engine writes its pipeline from the
///     parts.
/// </summary>
/// <remarks>
///     The composed query is <c>Where</c> (the filters), <c>GroupBy</c> (a <see cref="ReportKey" />), the ordering over the groups,
///     <c>Select</c> (a <see cref="ReportRow" /> of the key's parts and the aggregates) and <c>Take</c>. Every node comes from a typed lambda of the
///     catalog or of this library, rebound onto one parameter: no reflection, and nothing either engine has to compile.
/// </remarks>
public sealed class ReportPlan<TEntity> : ReportPlan
{
    internal ReportPlan(
        IReportSource source,
        IReadOnlyList<ReportColumn> columns,
        IReadOnlyList<ReportField?> columnFields,
        int? limit,
        IReadOnlyList<Expression<Func<TEntity, bool>>> filters,
        IReadOnlyList<ReportGroupPart<TEntity>> groups,
        IReadOnlyList<ReportAggregatePart<TEntity>> aggregates,
        IReadOnlyList<ReportOrderPart> order)
        : base(source, columns, columnFields, limit)
    {
        Filters = filters;
        Groups = groups;
        Aggregates = aggregates;
        Order = order;
    }

    /// <summary>The conditions, all of which a row meets.</summary>
    public IReadOnlyList<Expression<Func<TEntity, bool>>> Filters { get; }

    /// <summary>The groups, in order.</summary>
    public IReadOnlyList<ReportGroupPart<TEntity>> Groups { get; }

    /// <summary>The aggregates, in order, after the groups in the result.</summary>
    public IReadOnlyList<ReportAggregatePart<TEntity>> Aggregates { get; }

    /// <summary>The ordering, by result column.</summary>
    public IReadOnlyList<ReportOrderPart> Order { get; }

    /// <summary>The query over <paramref name="root" />, at most <paramref name="take" /> rows.</summary>
    /// <param name="root">The entity's rows as the engine serves them, with the tenant's filter and the visibility rules.</param>
    /// <param name="take">The most rows to read.</param>
    public IQueryable<ReportRow> Compose(IQueryable<TEntity> root, int take)
    {
        Ensure.Ensure.ThrowIfNull(root);
        var query = root;
        foreach (var filter in Filters)
            query = query.Where(filter);

        var grouped = query.GroupBy(KeyLambda());
        var group = Expression.Parameter(typeof(IGrouping<ReportKey, TEntity>), "g");
        var columns = ColumnReads(group);
        for (var i = 0; i < Order.Count; i++)
            grouped = ReportOrdering.Apply(grouped, Unboxed(columns[Order[i].Column]), group, Order[i].Descending, first: i == 0);

        var bindings = new MemberBinding[columns.Count];
        for (var i = 0; i < columns.Count; i++)
            bindings[i] = Expression.Bind(ReportSlots.Row(i), Boxed(columns[i]));
        var row = Expression.Lambda<Func<IGrouping<ReportKey, TEntity>, ReportRow>>(Expression.MemberInit(ReportSlots.NewRow, bindings), group);
        return grouped.Select(row).Take(take);
    }

    /// <summary><c>row => new ReportKey { Ti/Li/… = part(row) }</c>, one slot per group.</summary>
    private Expression<Func<TEntity, ReportKey>> KeyLambda()
    {
        var row = Expression.Parameter(typeof(TEntity), "row");
        var bindings = new MemberBinding[Groups.Count];
        for (var i = 0; i < Groups.Count; i++)
            bindings[i] = Expression.Bind(ReportSlots.Key(Groups[i].Slot, i), ParameterReplacer.Inline(Groups[i].Read, row));
        return Expression.Lambda<Func<TEntity, ReportKey>>(Expression.MemberInit(ReportSlots.NewKey, bindings), row);
    }

    /// <summary>Each result column read on a group, typed: the key's slots, then the aggregates.</summary>
    private List<Expression> ColumnReads(ParameterExpression group)
    {
        var key = Expression.MakeMemberAccess(group, GroupKey.Member);
        var reads = new List<Expression>(Groups.Count + Aggregates.Count);
        for (var i = 0; i < Groups.Count; i++)
            reads.Add(Expression.MakeMemberAccess(key, ReportSlots.Key(Groups[i].Slot, i)));
        foreach (var aggregate in Aggregates)
            reads.Add(aggregate.Value is null
                ? ParameterReplacer.Inline(CountSample, group)
                : ParameterReplacer.Inline(aggregate.Value, group));
        return reads;
    }

    // The catalog's aggregates answer object, so that one delegate type serves every member; ordering needs the typed value under the box.
    private static Expression Unboxed(Expression read)
        => read is UnaryExpression { NodeType: ExpressionType.Convert } box && box.Type == typeof(object) ? box.Operand : read;

    private static Expression Boxed(Expression read) => read.Type == typeof(object) ? read : Expression.Convert(read, typeof(object));

    private static readonly Expression<Func<IEnumerable<TEntity>, int>> CountSample = static rows => rows.Count();

    private static readonly MemberExpression GroupKey = (MemberExpression)((Expression<Func<IGrouping<ReportKey, TEntity>, ReportKey>>)(static g => g.Key)).Body;
}
