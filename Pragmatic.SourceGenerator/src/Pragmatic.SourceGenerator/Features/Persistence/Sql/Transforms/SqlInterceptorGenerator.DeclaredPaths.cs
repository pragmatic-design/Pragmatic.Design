using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

internal static partial class SqlInterceptorGenerator
{
    /// <summary>
    ///     A declared member's path through several navigations (<c>Order.Customer.Name</c>): one join per hop under the nested alias the lambda
    ///     translator gives the same path (<c>j_Order</c>, <c>j_Order_Customer</c>), and the same join text, so a Where on the same navigation
    ///     shares it rather than adding a second join under that alias.
    /// </summary>
    private static string? FlattenedPath(EntityModel entity, Func<INamedTypeSymbol, EntityModel?> entities, List<string> joins, string[] parts, out ColumnModel? column)
    {
        column = null;
        var hops = new List<string>();
        var current = entity;
        var alias = "t";
        for (var i = 0; i < parts.Length - 1; i++)
        {
            var navigation = current.Navigation(parts[i]);
            var target = navigation is null ? null : entities(navigation.Target);
            if (navigation is null || target is null || (navigation.Principal && current.HasCompositeKey))
                return null;
            var next = alias == "t" ? "j_" + parts[i] : alias + "_" + parts[i];
            hops.Add(current.Join(navigation, target, alias, next));
            current = target;
            alias = next;
        }

        column = current.Column(parts[parts.Length - 1]);
        if (column is null)
            return null;
        PlanBuilder.Merge(joins, hops);
        return column.Select(alias);
    }
}
